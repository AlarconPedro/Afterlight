using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace OPMColonias
{
    /// <summary>
    /// OPM-KSP: "só desenha o que dá para ver" (ideia do Sodium/OptiFine), aplicado ao IVA e ao FreeIva.
    ///
    /// 1) Mundo pela janela: no IVA o jogo desenha planeta, nuvens, céu e a própria nave por trás das paredes,
    ///    mesmo sem janela à vista. Algumas vezes por segundo uma câmera-sonda tira uma "foto" de 64x40 só das
    ///    superfícies opacas do interior; se não sobrar nenhum buraco (janela, vidro, cúpula), as câmeras do mundo
    ///    são desligadas até uma janela voltar a aparecer. Funciona em qualquer interior, sem lista de janelas.
    ///    Medido na Planetary Base (estufa SSPX): 13,5 -> 44 FPS com o mundo fora.
    /// 2) Interiores atrás de escotilha fechada: no IVA ficam visíveis o módulo atual e todos os alcançáveis por
    ///    escotilhas abertas, abrindo ou com janelinha (FreeIva), sem limite de distância. Só some o que está atrás de
    ///    escotilha fechada e opaca (invisível de qualquer jeito). Sem FreeIva no módulo, nada é escondido.
    /// 3) Vsync em degraus: com vsync ligado e FPS abaixo de 60, o jogo cai para 30/20/15 FPS fixos (medido: 25 FPS
    ///    com vsync contra ~50 sem). Desliga o vsync e limita em 60 FPS (sem degraus e sem gastar à toa).
    /// Tudo configurável em OPMColonias.cfg (nó OPM_CULLING).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class Culling : MonoBehaviour
    {
        // ---- configuração (estáticos para a bancada de medição poder ligar/desligar) ----
        public static bool MundoPelaJanela = true;
        public static bool Portais = true;              // do outro lado da escotilha, só o que aparece pelo vão dela
        public static bool AgruparInteriores = false;  // funde a geometria parada de cada interior (medido: piorou no Mac; desligado)
        public static bool InterioresPorEscotilha = true; // só desenha interiores alcançáveis por escotilha aberta/com janela
        public static bool RecortarJanela = true;   // com janela à vista, desenha o mundo só no retângulo das janelas
        public static float Margem = 0.08f;          // folga do recorte (fração da tela)
        public static bool VsyncDesligado = true;
        public static int LimiteFps = 60;
        public static float Intervalo = 0.15f;   // segundos entre "fotos" da sonda
        static bool lido;

        public static void LerConfig()
        {
            if (lido) return;
            lido = true;
            foreach (var no in GameDatabase.Instance.GetConfigNodes("OPM_CULLING"))
            {
                bool b; int i; float f;
                if (bool.TryParse(no.GetValue("mundoPelaJanela"), out b)) MundoPelaJanela = b;
                if (bool.TryParse(no.GetValue("interioresPorEscotilha"), out b)) InterioresPorEscotilha = b;
                if (bool.TryParse(no.GetValue("portais"), out b)) Portais = b;
                if (bool.TryParse(no.GetValue("agruparInteriores"), out b)) AgruparInteriores = b;
                if (bool.TryParse(no.GetValue("vsyncDesligado"), out b)) VsyncDesligado = b;
                if (bool.TryParse(no.GetValue("recortarJanela"), out b)) RecortarJanela = b;
                if (float.TryParse(no.GetValue("margemRecorte"), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out f)) Margem = Mathf.Clamp(f, 0f, 0.5f);
                if (int.TryParse(no.GetValue("limiteFps"), out i)) LimiteFps = i;
                if (float.TryParse(no.GetValue("intervalo"), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out f)) Intervalo = Mathf.Clamp(f, 0.05f, 1f);
            }
        }

        // ---- estado ----
        public static bool MundoDesligado { get; private set; }
        public static float UltimoBuraco { get; private set; }
        public static Color32[] UltimosPixels;
        public static Rect UltimaJanela = new Rect(0, 0, 1, 1); // retângulo (viewport 0..1) que contém todas as janelas da última foto
        public static bool Recortando { get; private set; } // última foto da sonda (64x40), para depuração // fração de pixels com janela na última foto

        readonly List<Camera> mundoOff = new List<Camera>();
        Camera sonda;
        RenderTexture rt;
        Texture2D leitura;
        Shader opaco;
        bool semShader;
        CameraClearFlags clearOriginal;
        Color fundoOriginal;
        float proxFoto;
        Quaternion rotUltimaFoto;
        Vector3 posUltimaFoto;
        float proxInteriores;
        bool estavaIva;

        // FreeIva: parte onde o kerbal está andando (quando desafivelado)
        static PropertyInfo pFreeIvaParte; static FieldInfo fFreeIvaParte; static bool freeIvaProcurado;

        void Start()
        {
            LerConfig();
            EscondidosAgora = escondidosPorNos;
            GameEvents.onVesselChange.Add(AoTrocarNave);
        }

        void OnDestroy()
        {
            GameEvents.onVesselChange.Remove(AoTrocarNave);
            RestaurarTudo();
            if (sonda != null) Destroy(sonda.gameObject);
            if (rt != null) { rt.Release(); Destroy(rt); }
            if (leitura != null) Destroy(leitura);
        }

        void AoTrocarNave(Vessel v) { RestaurarTudo(); }

        public static bool EmIva()
        {
            var cm = CameraManager.Instance;
            return cm != null && (cm.currentCameraMode == CameraManager.CameraMode.IVA || cm.currentCameraMode == CameraManager.CameraMode.Internal);
        }

        void LateUpdate()
        {
            bool iva = EmIva();
            if (iva != estavaIva) { RestaurarTudo(); estavaIva = iva; proxFoto = 0; }

            if (!iva) return;

            if (InterioresPorEscotilha) AtualizarInteriores(); else MostrarInteriores();

            if (!MundoPelaJanela) { TirarRecorte(); LigarMundo(); return; }
            var cam = InternalCamera.Instance != null ? InternalCamera.Instance.GetComponent<Camera>() : null;
            if (cam == null) return;
            // com o mundo desligado, qualquer giro ou passo (FreeIva) dispara nova checagem na hora
            bool girou = (MundoDesligado || Recortando) && (Quaternion.Angle(cam.transform.rotation, rotUltimaFoto) > (Recortando ? 1.5f : 3f)
                || (cam.transform.position - posUltimaFoto).sqrMagnitude > 0.04f);
            if (Time.unscaledTime < proxFoto && !girou) { AplicarRecorte(cam); return; }
            proxFoto = Time.unscaledTime + Intervalo;
            rotUltimaFoto = cam.transform.rotation;
            posUltimaFoto = cam.transform.position;

            float buraco = Fotografar(cam);
            UltimoBuraco = buraco;
            if (buraco < 0f) { LigarMundo(); return; }      // sonda indisponível: não arrisca
            if (buraco > 0f) { LigarMundo(); AplicarRecorte(cam); } else DesligarMundo(cam);
        }

        // ---------- 1b) recorte: mundo só no retângulo das janelas ----------
        readonly List<Camera> recortadas = new List<Camera>();

        void AplicarRecorte(Camera interna)
        {
            if (MundoDesligado) return;
            var r = UltimaJanela;
            if (!RecortarJanela || r.width * r.height > 0.8f) { TirarRecorte(); return; }
            foreach (var c in Camera.allCameras)
            {
                if (c == interna || c == sonda || c.targetTexture != null || c.name.StartsWith("UI") || c.depth >= interna.depth) continue;
                if (!recortadas.Contains(c)) recortadas.Add(c);
            }
            foreach (var c in recortadas)
            {
                if (c == null) continue;
                c.rect = new Rect(0, 0, 1, 1);
                c.ResetProjectionMatrix();
                var m = c.projectionMatrix;
                // mesma projeção da tela inteira, mas só a área r é desenhada (o resto é cortado antes de chegar à GPU)
                var escala = Matrix4x4.TRS(new Vector3(1f / r.width - 1f, 1f / r.height - 1f, 0f), Quaternion.identity, new Vector3(1f / r.width, 1f / r.height, 1f));
                var desloc = Matrix4x4.TRS(new Vector3(-r.x * 2f / r.width, -r.y * 2f / r.height, 0f), Quaternion.identity, Vector3.one);
                c.rect = r;
                c.projectionMatrix = desloc * escala * m;
            }
            Recortando = true;
        }

        void TirarRecorte()
        {
            if (!Recortando) return;
            foreach (var c in recortadas) if (c != null) { c.rect = new Rect(0, 0, 1, 1); c.ResetProjectionMatrix(); }
            recortadas.Clear();
            Recortando = false;
        }

        // ---------- 1) mundo pela janela ----------
        /// <summary>Fração de pixels sem superfície opaca do interior (0 = nenhuma janela à vista); -1 se não deu para medir.</summary>
        public float Fotografar(Camera cam, Quaternion? rotacao = null, Vector3? posicao = null)
        {
            if (semShader) return -1f;
            if (opaco == null)
            {
                opaco = Shader.Find("Unlit/Color") ?? Shader.Find("KSP/Unlit") ?? Shader.Find("Unlit/Texture");
                if (opaco == null) { semShader = true; Debug.Log("[OPM Culling] sem shader para a sonda; regra do mundo desligada"); return -1f; }
                Debug.Log("[OPM Culling] sonda usa " + opaco.name);
            }
            if (sonda == null)
            {
                var go = new GameObject("OPM_CullingSonda");
                sonda = go.AddComponent<Camera>();
                sonda.enabled = false;
                rt = new RenderTexture(64, 40, 16, RenderTextureFormat.ARGB32);
                leitura = new Texture2D(64, 40, TextureFormat.ARGB32, false);
            }
            sonda.CopyFrom(cam);
            sonda.enabled = false;
            if (rotacao.HasValue) sonda.transform.rotation = rotacao.Value;
            if (posicao.HasValue) sonda.transform.position = posicao.Value;
            sonda.targetTexture = rt;
            sonda.clearFlags = CameraClearFlags.SolidColor;
            sonda.backgroundColor = new Color(0, 0, 0, 0);
            sonda.allowHDR = false; sonda.allowMSAA = false;
            sonda.RenderWithShader(opaco, "RenderType");

            var antes = RenderTexture.active;
            RenderTexture.active = rt;
            leitura.ReadPixels(new Rect(0, 0, 64, 40), 0, 0, false);
            RenderTexture.active = antes;
            var px = leitura.GetPixels32();
            UltimosPixels = px;
            int vazios = 0, x0 = 64, y0 = 40, x1 = -1, y1 = -1;
            for (int i = 0; i < px.Length; i++)
                if (px[i].a < 128)
                {
                    vazios++;
                    int x = i % 64, y = i / 64;
                    if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
                }
            if (vazios > 0 && !rotacao.HasValue && !posicao.HasValue)
            {
                float ax = Mathf.Max(0f, x0 / 64f - Margem), ay = Mathf.Max(0f, y0 / 40f - Margem);
                float bx = Mathf.Min(1f, (x1 + 1) / 64f + Margem), by = Mathf.Min(1f, (y1 + 1) / 40f + Margem);
                UltimaJanela = new Rect(ax, ay, bx - ax, by - ay);
            }
            return vazios / (float)px.Length;
        }

        void DesligarMundo(Camera interna)
        {
            if (MundoDesligado) return;
            TirarRecorte();
            foreach (var c in Camera.allCameras)
            {
                if (c == interna || c == sonda || c.targetTexture != null) continue;
                if (c.name.StartsWith("UI") || c.depth >= interna.depth) continue;
                c.enabled = false;
                mundoOff.Add(c);
            }
            clearOriginal = interna.clearFlags;
            fundoOriginal = interna.backgroundColor;
            interna.clearFlags = CameraClearFlags.SolidColor;
            interna.backgroundColor = Color.black;
            MundoDesligado = true;
        }

        void LigarMundo()
        {
            if (!MundoDesligado) return;
            foreach (var c in mundoOff) if (c != null) c.enabled = true;
            mundoOff.Clear();
            var interna = InternalCamera.Instance != null ? InternalCamera.Instance.GetComponent<Camera>() : null;
            if (interna != null) { interna.clearFlags = clearOriginal; interna.backgroundColor = fundoOriginal; }
            MundoDesligado = false;
        }

        // ---------- 2) interiores distantes ----------
        static Part ParteAtual()
        {
            if (!freeIvaProcurado)
            {
                freeIvaProcurado = true;
                var t = AssemblyLoader.loadedAssemblies.SelectMany(a => { try { return a.assembly.GetTypes(); } catch { return new Type[0]; } })
                    .FirstOrDefault(x => x.FullName == "FreeIva.FreeIva");
                if (t != null)
                {
                    pFreeIvaParte = t.GetProperty("CurrentPart", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (pFreeIvaParte == null) fFreeIvaParte = t.GetField("CurrentPart", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                }
            }
            Part p = null;
            try { p = (pFreeIvaParte?.GetValue(null, null) ?? fFreeIvaParte?.GetValue(null)) as Part; } catch { }
            if (p != null) return p;
            var k = CameraManager.Instance != null ? CameraManager.Instance.IVACameraActiveKerbal : null;
            return k != null ? k.InPart : null;
        }

        // FreeIva: escotilhas (estado, escotilha do outro lado, janelinha)
        static Type tHatch; static PropertyInfo pEstado, pConectada; static FieldInfo fJanelinha; static bool hatchProcurado;

        static bool PrepararHatch()
        {
            if (hatchProcurado) return tHatch != null;
            hatchProcurado = true;
            tHatch = AssemblyLoader.loadedAssemblies.SelectMany(a => { try { return a.assembly.GetTypes(); } catch { return new Type[0]; } })
                .FirstOrDefault(x => x.FullName == "FreeIva.FreeIvaHatch");
            if (tHatch == null) return false;
            const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            pEstado = tHatch.GetProperty("CurrentState", F);
            pConectada = tHatch.GetProperty("ConnectedHatch", F);
            fJanelinha = tHatch.GetField("m_windowRenderer", F);
            if (pEstado == null || pConectada == null) { tHatch = null; return false; }
            return true;
        }

        /// <summary>Partes cujo interior dá para ver a partir de "atual", com o retângulo de tela pelo qual cada uma aparece
        /// (portal = vão da escotilha; recursivo: cada escotilha seguinte só restringe mais). Atravessa escotilhas abertas,
        /// abrindo ou com janelinha. null = não dá para saber (sem FreeIva ou módulo sem escotilhas) — aí nada é escondido.</summary>
        static Dictionary<Part, Rect> Alcancaveis(Part atual, Camera cam)
        {
            if (!PrepararHatch() || atual == null || atual.internalModel == null) return null;
            if (atual.internalModel.GetComponentsInChildren(tHatch, true).Length == 0) return null;
            var vistos = new Dictionary<Part, Rect> { { atual, new Rect(0, 0, 1, 1) } };
            var fila = new Queue<Part>(); fila.Enqueue(atual);
            int passos = 0;
            while (fila.Count > 0 && passos++ < 200)
            {
                var p = fila.Dequeue();
                if (p.internalModel == null) continue;
                var rp = vistos[p];
                foreach (var h in p.internalModel.GetComponentsInChildren(tHatch, true))
                {
                    try
                    {
                        int estado = Convert.ToInt32(pEstado.GetValue(h, null));   // 0 = fechada
                        bool passa = estado != 0 || (fJanelinha != null && fJanelinha.GetValue(h) as Renderer != null);
                        if (!passa) continue;
                        var outra = pConectada.GetValue(h, null) as InternalModule;
                        var q = outra != null ? outra.part : null;
                        if (q == null) continue;
                        var r = (Portais && cam != null) ? Interseccao(rp, RetanguloNaTela(((Component)h).gameObject, cam, rp)) : rp;
                        if (r.width <= 0f || r.height <= 0f) continue;
                        Rect antes;
                        if (vistos.TryGetValue(q, out antes))
                        {
                            var u = Uniao(antes, r);
                            if (u == antes) continue;
                            vistos[q] = u;
                        }
                        else vistos[q] = r;
                        fila.Enqueue(q);
                    }
                    catch { return null; }
                }
            }
            return vistos;
        }

        static Rect Interseccao(Rect a, Rect b)
        {
            float x0 = Mathf.Max(a.xMin, b.xMin), y0 = Mathf.Max(a.yMin, b.yMin), x1 = Mathf.Min(a.xMax, b.xMax), y1 = Mathf.Min(a.yMax, b.yMax);
            return x1 > x0 && y1 > y0 ? Rect.MinMaxRect(x0, y0, x1, y1) : new Rect(0, 0, 0, 0);
        }
        static Rect Uniao(Rect a, Rect b) => Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

        static readonly Vector3[] cantos = new Vector3[8];
        /// <summary>Retângulo de tela (viewport) de um objeto; se a câmera estiver dentro/atrás dele, devolve "seNaoDer" (conservador).</summary>
        static Rect RetanguloNaTela(GameObject go, Camera cam, Rect seNaoDer)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return seNaoDer;
            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return RetanguloDeCaixa(b, cam, seNaoDer, 0.03f);
        }

        static Rect RetanguloDeCaixa(Bounds b, Camera cam, Rect seNaoDer, float margem)
        {
            var e = b.extents; var c = b.center;
            if (new Bounds(c, b.size + Vector3.one * 0.6f).Contains(cam.transform.position)) return seNaoDer;
            float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f;
            for (int i = 0; i < 8; i++)
            {
                var v = cam.WorldToViewportPoint(c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z));
                if (v.z <= 0.01f) return seNaoDer;
                if (v.x < x0) x0 = v.x; if (v.x > x1) x1 = v.x; if (v.y < y0) y0 = v.y; if (v.y > y1) y1 = v.y;
            }
            return Rect.MinMaxRect(x0 - margem, y0 - margem, x1 + margem, y1 + margem);
        }

        readonly HashSet<Renderer> escondidosPorNos = new HashSet<Renderer>();
        /// <summary>Renderers escondidos agora pelas regras de escotilha/portal (o agrupamento religa por um instante).</summary>
        public static HashSet<Renderer> EscondidosAgora = new HashSet<Renderer>();
        readonly Dictionary<Part, Renderer[]> renderersDaParte = new Dictionary<Part, Renderer[]>();

        Renderer[] RenderersDe(Part p)
        {
            Renderer[] rs;
            if (!renderersDaParte.TryGetValue(p, out rs) || rs.Length > 0 && rs[0] == null)
                renderersDaParte[p] = rs = p.internalModel.GetComponentsInChildren<Renderer>(true);
            return rs;
        }

        void AtualizarInteriores()
        {
            if (Time.unscaledTime < proxInteriores) return;
            proxInteriores = Time.unscaledTime + 0.15f;      // escotilha abrindo / giro de câmera aparecem em até 0,15 s
            var v = FlightGlobals.ActiveVessel;
            var cam = InternalCamera.Instance != null ? InternalCamera.Instance.GetComponent<Camera>() : null;
            if (v == null || cam == null) return;
            var atual = ParteAtual();
            var visiveis = Alcancaveis(atual, cam);
            if (visiveis == null) { MostrarInteriores(); return; }
            var querEsconder = new HashSet<Renderer>();
            foreach (var p in v.parts)
            {
                if (p.internalModel == null || p == atual) continue;
                Rect r;
                bool alcancavel = visiveis.TryGetValue(p, out r);
                foreach (var rd in RenderersDe(p))
                {
                    if (rd == null) continue;
                    if (!alcancavel) { querEsconder.Add(rd); continue; }
                    if (!Portais) continue;
                    var tela = RetanguloDeCaixa(rd.bounds, cam, r, 0f);
                    if (Interseccao(tela, r).width <= 0f) querEsconder.Add(rd);
                }
            }
            foreach (var rd in escondidosPorNos.Where(x => x == null || !querEsconder.Contains(x)).ToList())
            {
                if (rd != null) rd.enabled = true;
                escondidosPorNos.Remove(rd);
            }
            foreach (var rd in querEsconder)
                if (!escondidosPorNos.Contains(rd) && rd.enabled) { rd.enabled = false; escondidosPorNos.Add(rd); }
        }

        void MostrarInteriores()
        {
            foreach (var rd in escondidosPorNos) if (rd != null) rd.enabled = true;
            escondidosPorNos.Clear();
        }

        void RestaurarTudo()
        {
            TirarRecorte();
            LigarMundo();
            MostrarInteriores();
        }
    }

    /// <summary>Aplica vsync desligado + limite de FPS em toda cena (o menu de opções do KSP religa o vsync).</summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class QuadrosSemDegraus : MonoBehaviour
    {
        void Awake() { DontDestroyOnLoad(this); GameEvents.onLevelWasLoadedGUIReady.Add(AoCarregar); }
        void AoCarregar(GameScenes s)
        {
            if (s == GameScenes.LOADING) return;
            Culling.LerConfig();
            if (!Culling.VsyncDesligado) return;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Culling.LimiteFps > 0 ? Culling.LimiteFps : -1;
        }
    }
}
