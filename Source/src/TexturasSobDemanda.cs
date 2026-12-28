using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using static OPMColonias.Txt;

namespace OPMColonias
{
    /// <summary>
    /// OPM-KSP: texturas de peças sob demanda.
    /// O KSP mantém na memória as texturas de TODAS as peças e interiores carregados (no pacote, ~4 GB que nenhuma nave
    /// em voo usa). Fora do hangar, cada textura de peça/interior que nenhuma nave carregada usa é "estacionada": o
    /// mesmo objeto Texture2D vira 4x4 (os materiais continuam apontando para ele) e a memória volta para o sistema.
    /// Quando uma peça passa a existir (nave entra no alcance, lançamento, IVA, troca de textura por B9PartSwitch/TU via
    /// GameDatabase.GetTexture), a textura é recarregada do arquivo original (DDS direto; PNG/JPG decodificado e
    /// comprimido como o jogo faz). No hangar tudo volta, porque a lista de peças desenha os ícones com essas texturas.
    /// Configurável em OPMColonias.cfg, nó OPM_TEXTURAS (ativo, minimoKB).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class TexturasSobDemanda : MonoBehaviour
    {
        /// <summary>Uma textura de peça: onde ela está no disco e qual objeto está valendo agora (original ou marcador).</summary>
        class Registro
        {
            public string arquivo; public bool normal; public long bytes;
            public GameDatabase.TextureInfo info;
            public Texture2D atual;           // textura carregada (null quando estacionada)
            public Texture2D marcador;        // 4x4 que fica nos materiais enquanto estacionada
            public TextureWrapMode wrap; public FilterMode filtro; public int aniso;
            public List<KeyValuePair<Material, int>> usos = new List<KeyValuePair<Material, int>>();
        }

        static readonly Dictionary<Texture2D, Registro> porOriginal = new Dictionary<Texture2D, Registro>();   // textura carregada -> registro
        static readonly Dictionary<Texture2D, Registro> porMarcador = new Dictionary<Texture2D, Registro>();   // marcador -> registro (estacionadas)
        static readonly List<Registro> registros = new List<Registro>();
        static readonly Dictionary<Texture2D, Registro> marcadores = new Dictionary<Texture2D, Registro>();       // todo marcador já criado
        static bool ativo = true, catalogado;
        static int minimoKB = 256;
        static readonly List<int> ids = new List<int>();

        void Awake()
        {
            DontDestroyOnLoad(this);
            try
            {
                var h = new Harmony("opm.texturas.sobdemanda");
                h.Patch(AccessTools.Method(typeof(Part), "Awake"), postfix: new HarmonyMethod(typeof(TexturasSobDemanda), nameof(DepoisPartAwake)));
                h.Patch(AccessTools.Method(typeof(Part), "CreateInternalModel"), postfix: new HarmonyMethod(typeof(TexturasSobDemanda), nameof(DepoisInterior)));
                foreach (var m in typeof(GameDatabase).GetMethods(BindingFlags.Instance | BindingFlags.Public).Where(m => m.Name == "GetTexture" && m.ReturnType == typeof(Texture2D)))
                    h.Patch(m, postfix: new HarmonyMethod(typeof(TexturasSobDemanda), nameof(DepoisGetTexture)));
            }
            catch (Exception e) { Debug.LogWarning("[OPM Texturas] patches não aplicados, recurso desligado: " + e.Message); ativo = false; }
            GameEvents.onLevelWasLoadedGUIReady.Add(OnCena);
        }

        static void LerConfig()
        {
            foreach (var no in GameDatabase.Instance.GetConfigNodes("OPM_TEXTURAS"))
            {
                bool b; int i;
                if (bool.TryParse(no.GetValue("ativo"), out b)) ativo = b;
                if (int.TryParse(no.GetValue("minimoKB"), out i)) minimoKB = i;
                float f;
                if (float.TryParse(no.GetValue("orcamentoMs"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f)) orcamentoMs = f;
            }
        }

        void OnCena(GameScenes s)
        {
            if (!catalogado && (s == GameScenes.MAINMENU || s == GameScenes.SPACECENTER)) { LerConfig(); if (ativo) Catalogar(); catalogado = true; }
            if (!ativo || !catalogado) return;
            StopAllCoroutines();
            // Só em voo vale liberar (é onde há lag). Fora do voo (Centro Espacial, hangar, rastreamento) tudo fica
            // nítido como no jogo original: o que estava liberado volta com prioridade, antes de o jogador abrir o hangar.
            if (s == GameScenes.FLIGHT) StartCoroutine(Estacionar(true));
            else StartCoroutine(RestaurarTodas());
        }

        // ---------- catálogo: texturas usadas SÓ por materiais de peças/interiores/ícones, com arquivo conhecido ----------
        static void Catalogar()
        {
            var t0 = Time.realtimeSinceStartup;
            var matsPecas = new HashSet<Material>();
            foreach (var ap in PartLoader.LoadedPartsList)
            {
                if (ap?.partPrefab != null) Mats(ap.partPrefab.gameObject, matsPecas);
                if (ap?.iconPrefab != null) Mats(ap.iconPrefab, matsPecas);
            }
            if (PartLoader.Instance != null)
            {
                foreach (var im in PartLoader.Instance.internalParts) if (im != null) Mats(im.gameObject, matsPecas);
                foreach (var pr in PartLoader.Instance.internalProps) if (pr != null) Mats(pr.gameObject, matsPecas);
            }
            var dePecas = new HashSet<Texture2D>(); var deOutros = new HashSet<Texture2D>(); var dePlanetas = new HashSet<Texture2D>();
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                var alvo = matsPecas.Contains(m) ? dePecas : DePlaneta(m) ? dePlanetas : deOutros;
                ids.Clear(); m.GetTexturePropertyNameIDs(ids);
                foreach (var id in ids) if (m.GetTexture(id) is Texture2D t) alvo.Add(t);
            }
            // Terreno, planeta, oceano, atmosfera e céu: o terreno é desenhado em pedaços que surgem conforme a câmera
            // chega perto, então "não está na tela agora" não vale para eles. Essas texturas nunca são liberadas.
            dePecas.ExceptWith(dePlanetas);

            // Cópia em RAM ("legível") das texturas de peças: só serve para código que lê pixels, e nenhuma peça faz isso
            // com a própria textura. A cópia da placa de vídeo fica; a da RAM é solta. Mapas normais (nome _n/_nrm/_normal)
            // ficam legíveis: o KSP lê pixels quando um mod pede a textura "como normal map".
            int soltas = 0; long ram = 0;
            foreach (var ti in GameDatabase.Instance.databaseTexture)
            {
                var t = ti?.texture;
                if (t == null || !t.isReadable || !dePecas.Contains(t) || PareceNormal(ti.name)) continue;
                try { long b = Bytes(t); t.Apply(false, true); soltas++; ram += b; }
                catch (Exception e) { Debug.LogWarning("[OPM Texturas] não soltou a cópia de " + ti.name + ": " + e.Message); }
            }
            Debug.Log($"[OPM Texturas] cópia em RAM solta de {soltas} texturas de peças ({MB(ram)})");
            ListarLegiveis();

            var raiz = Path.GetFullPath(KSPUtil.ApplicationRootPath + "GameData");
            int semArquivo = 0, compartilhadas = 0;
            foreach (var ti in GameDatabase.Instance.databaseTexture)
            {
                var t = ti?.texture;
                if (t == null || !dePecas.Contains(t) || t.isReadable || porOriginal.ContainsKey(t)) continue;
                // Usada também fora das peças (cópias de material de mods, KSC…): entra igual. Ao estacionar, qualquer
                // objeto ativo que use a textura a mantém; ao abrir cada cena, objetos ativos com marcador são restaurados.
                if (deOutros.Contains(t)) compartilhadas++;
                long b = Bytes(t);
                if (b < minimoKB * 1024L) continue;
                var arq = Achar(raiz, ti.name);
                if (arq == null) { semArquivo++; continue; }
                var r = new Registro { arquivo = arq, normal = ti.isNormalMap, bytes = b, info = ti, atual = t };
                porOriginal[t] = r; registros.Add(r);
            }
            Debug.Log($"[OPM Texturas] catálogo: {registros.Count} texturas de peças/interiores ({MB(registros.Sum(o => o.bytes))}); {compartilhadas} delas também usadas fora das peças; {semArquivo} sem arquivo DDS/PNG/JPG ficam fixas; {Time.realtimeSinceStartup - t0:F1}s");
        }

        static bool DePlaneta(Material m)
        {
            var n = m.shader != null ? m.shader.name : "";
            return n.IndexOf("Terrain", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("PQS", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Planet", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Scaled", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Ocean", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Atmosphere", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Sky", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Parallax", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("EVE", StringComparison.Ordinal) >= 0 || n.IndexOf("Scatterer", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Ring", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Kopernicus", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static bool PareceNormal(string url)
        {
            var n = url.ToLowerInvariant();
            return n.EndsWith("_n") || n.EndsWith("_nrm") || n.EndsWith("_normal") || n.EndsWith("_norm") || n.Contains("normal");
        }

        /// <summary>O que sobrou legível (com cópia em RAM), agrupado por mod — base para decidir o próximo corte.</summary>
        static void ListarLegiveis()
        {
            var url = new Dictionary<Texture2D, string>();
            foreach (var ti in GameDatabase.Instance.databaseTexture) if (ti?.texture != null) url[ti.texture] = ti.name;
            var grupos = new Dictionary<string, KeyValuePair<int, long>>();
            long total = 0;
            foreach (var t in Resources.FindObjectsOfTypeAll<Texture2D>())
            {
                if (!t.isReadable) continue;
                string g = url.TryGetValue(t, out var u) ? u.Split('/')[0] + (u.Contains("/PluginData/") ? " (PluginData)" : "")
                                                         : "(fora do GameDatabase) " + (string.IsNullOrEmpty(t.name) ? "sem nome" : t.name.Split(' ', '_', '/')[0]);
                long b = Bytes(t); total += b;
                grupos.TryGetValue(g, out var kv);
                grupos[g] = new KeyValuePair<int, long>(kv.Key + 1, kv.Value + b);
            }
            var sb = new System.Text.StringBuilder($"[OPM Texturas] legíveis restantes: {MB(total)}");
            foreach (var g in grupos.OrderByDescending(x => x.Value.Value).Take(30)) sb.Append($"\n  {MB(g.Value.Value),7} {g.Value.Key,5}x {g.Key}");
            Debug.Log(sb.ToString());
        }

        static string Achar(string raiz, string url)
        {
            foreach (var ext in new[] { ".dds", ".png", ".jpg", ".jpeg" })
            {
                var p = Path.Combine(raiz, url + ext);
                if (File.Exists(p)) return p;
            }
            return null;
        }

        static void Mats(GameObject go, HashSet<Material> dest)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials) if (m != null) dest.Add(m);
        }

        static void Texturas(GameObject go, HashSet<Texture2D> dest)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    ids.Clear(); m.GetTexturePropertyNameIDs(ids);
                    foreach (var id in ids) if (m.GetTexture(id) is Texture2D t) dest.Add(t);
                }
        }

        // ---------- estacionar ----------
        IEnumerator Estacionar(bool voo)
        {
            yield return new WaitForSecondsRealtime(voo ? 5 : 2);   // deixa as naves da cena carregarem
            var t0 = Time.realtimeSinceStartup;
            int voltaram = RestaurarCena();   // objetos desta cena que ficaram com marcador (ex.: KSC depois do voo)
            var emUso = new HashSet<Texture2D>();
            foreach (var r in FindObjectsOfType<Renderer>())       // tudo que está ativo na cena
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    ids.Clear(); m.GetTexturePropertyNameIDs(ids);
                    foreach (var id in ids) if (m.GetTexture(id) is Texture2D t) emUso.Add(t);
                }
            if (FlightGlobals.Vessels != null)
                foreach (var v in FlightGlobals.Vessels.Where(v => v != null && v.loaded))
                    foreach (var p in v.parts) { Texturas(p.gameObject, emUso); if (p.internalModel != null) Texturas(p.internalModel.gameObject, emUso); }

            // onde cada textura carregada aparece agora (inclui cópias de material criadas em voo)
            var alvo = registros.Where(r => r.atual != null && !emUso.Contains(r.atual)).ToDictionary(r => r.atual);
            foreach (var r in alvo.Values) r.usos.Clear();
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                ids.Clear(); m.GetTexturePropertyNameIDs(ids);
                foreach (var id in ids)
                    if (m.GetTexture(id) is Texture2D t && alvo.TryGetValue(t, out var r)) r.usos.Add(new KeyValuePair<Material, int>(m, id));
            }

            int n = 0; long liberado = 0;
            foreach (var r in alvo.Values)
            {
                try { Estacionar(r); n++; liberado += r.bytes; }
                catch (Exception e) { Debug.LogWarning("[OPM Texturas] não estacionou " + r.info.name + ": " + e.Message); }
                if (n % 200 == 0) yield return null;
            }
            Debug.Log($"[OPM Texturas] restauradas para a cena: {voltaram}; estacionadas agora: {n} ({MB(liberado)}) em {Time.realtimeSinceStartup - t0:F1}s; total estacionadas {porMarcador.Count} ({MB(porMarcador.Values.Sum(o => o.bytes))}); em uso mantidas: {registros.Count(r => r.atual != null)}");
            int volta = 0;
            while (true)   // rede de segurança: peças que surgiram sem passar pelos ganchos
            {
                yield return new WaitForSecondsRealtime(5);
                if (marcadores.Count == 0) continue;
                if (++volta % 6 == 0) { RestaurarCena(); continue; }   // a cada 30 s, a cena inteira
                if (FlightGlobals.Vessels == null) continue;
                foreach (var v in FlightGlobals.Vessels.Where(v => v != null && v.loaded).ToList())
                    foreach (var p in v.parts) { RestaurarDe(p.gameObject); if (p.internalModel != null) RestaurarDe(p.internalModel.gameObject); }
            }
        }

        static void Estacionar(Registro r)
        {
            var t = r.atual;
            if (r.marcador == null)
            {
                r.marcador = Miniatura(t, r.normal);
                marcadores[r.marcador] = r;
            }
            r.wrap = t.wrapMode; r.filtro = t.filterMode; r.aniso = t.anisoLevel;
            foreach (var u in r.usos) if (u.Key != null) u.Key.SetTexture(u.Value, r.marcador);
            r.info.texture = r.marcador;
            porOriginal.Remove(t); porMarcador[r.marcador] = r; r.atual = null;
            Destroy(t);
        }

        /// <summary>A própria textura reduzida a 64 px (feito na placa de vídeo): é o que aparece enquanto ela não volta.</summary>
        static Texture2D Miniatura(Texture2D t, bool normal)
        {
            int w = 64, h = Math.Max(4, 64 * t.height / Math.Max(1, t.width));
            if (h > 64) { h = 64; w = Math.Max(4, 64 * t.width / Math.Max(1, t.height)); }
            var mk = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = t.name };
            try
            {
                var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
                var antes = RenderTexture.active;
                Graphics.Blit(t, rt);
                RenderTexture.active = rt;
                mk.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                RenderTexture.active = antes;
                RenderTexture.ReleaseTemporary(rt);
            }
            catch
            {
                var cor = normal ? new Color(0.5f, 0.5f, 0.5f, 0.5f) : new Color(0.5f, 0.5f, 0.5f, 1f);
                mk.SetPixels(Enumerable.Repeat(cor, w * h).ToArray());
            }
            mk.Apply(true, true);
            return mk;
        }

        IEnumerator RestaurarTodas()
        {
            foreach (var r in porMarcador.Values.ToList()) Pedir(r, false);
            yield break;
        }

        // ---------- restaurar (progressivo) ----------
        // Pedido -> thread de fundo lê e prepara o arquivo -> o jogo entrega para a placa de vídeo dentro de um orçamento
        // de tempo por quadro. Enquanto isso a peça usa o marcador (a própria textura em 64 px, "macinha").
        class Pronto { public Registro r; public int w, h; public TextureFormat f; public bool mips; public byte[] dados; public byte[] imagem; public string cache; public string erro; }

        static readonly System.Collections.Concurrent.ConcurrentQueue<Registro> filaAlta = new System.Collections.Concurrent.ConcurrentQueue<Registro>();
        static readonly System.Collections.Concurrent.ConcurrentQueue<Registro> filaBaixa = new System.Collections.Concurrent.ConcurrentQueue<Registro>();
        static readonly System.Collections.Concurrent.ConcurrentQueue<Pronto> prontos = new System.Collections.Concurrent.ConcurrentQueue<Pronto>();
        static readonly HashSet<Registro> pedidos = new HashSet<Registro>();
        static readonly System.Threading.AutoResetEvent acordar = new System.Threading.AutoResetEvent(false);
        static System.Threading.Thread trabalhador;
        static string pastaCache;
        static float orcamentoMs = 4f, proximoAviso, proximaVarredura;
        static bool varrer;

        static void Pedir(Registro r, bool urgente)
        {
            if (r.atual != null || !pedidos.Add(r)) return;
            (urgente ? filaAlta : filaBaixa).Enqueue(r);
            if (trabalhador == null)
            {
                pastaCache = Path.Combine(KSPUtil.ApplicationRootPath, "GameData", "OPMIntegracoes", "PluginData", "Texturas");
                Directory.CreateDirectory(pastaCache);
                trabalhador = new System.Threading.Thread(Trabalhar) { IsBackground = true, Name = "OPM Texturas" };
                trabalhador.Start();
            }
            acordar.Set();
        }

        static void Trabalhar()
        {
            while (true)
            {
                Registro r;
                if (!filaAlta.TryDequeue(out r) && !filaBaixa.TryDequeue(out r)) { acordar.WaitOne(); continue; }
                var p = new Pronto { r = r };
                try
                {
                    if (r.arquivo.EndsWith(".dds", StringComparison.OrdinalIgnoreCase)) LerDDS(File.ReadAllBytes(r.arquivo), p);
                    else
                    {
                        var fi = new FileInfo(r.arquivo);
                        p.cache = Path.Combine(pastaCache, ((uint)(r.arquivo + fi.Length + fi.LastWriteTimeUtc.Ticks + r.normal).GetHashCode()).ToString("x8") + ".bin");
                        if (!LerCache(p)) p.imagem = File.ReadAllBytes(r.arquivo);
                    }
                }
                catch (Exception e) { p.erro = e.Message; }
                prontos.Enqueue(p);
            }
        }

        void Update()
        {
            if (!catalogado || !ativo) return;
            var t0 = Time.realtimeSinceStartup;
            bool pesada = false;
            // fora do voo não há o que preservar: carrega o mais rápido possível (dez vezes o orçamento do voo)
            float orcamento = HighLogic.LoadedSceneIsFlight ? orcamentoMs : orcamentoMs * 10f;
            while ((Time.realtimeSinceStartup - t0) * 1000f < orcamento && (!pesada || !HighLogic.LoadedSceneIsFlight) && prontos.TryDequeue(out var p))
            {
                pedidos.Remove(p.r);
                if (p.erro != null) { Debug.LogWarning($"[OPM Texturas] falha ao restaurar {p.r.arquivo}: {p.erro}"); continue; }
                try
                {
                    Texture2D t;
                    if (p.imagem != null) { t = Decodificar(p); pesada = true; }   // PNG/JPG sem cache: no máximo um por quadro
                    else
                    {
                        t = new Texture2D(p.w, p.h, p.f, p.mips);
                        var esperado = (int)t.GetRawTextureData<byte>().Length;
                        if (p.dados.Length != esperado) Array.Resize(ref p.dados, esperado);   // DDS com menos mips: completa
                        t.LoadRawTextureData(p.dados);
                        t.Apply(false, true);
                    }
                    Concluir(p.r, t);
                    varrer = true;
                }
                catch (Exception e) { Debug.LogWarning($"[OPM Texturas] falha ao restaurar {p.r.arquivo}: {e.Message}"); }
            }
            // troca o marcador pela textura nas peças carregadas (cópias de material feitas enquanto estava estacionada)
            if (varrer && Time.realtimeSinceStartup >= proximaVarredura)
            {
                varrer = false; proximaVarredura = Time.realtimeSinceStartup + 0.5f;
                if (HighLogic.LoadedSceneIsFlight && FlightGlobals.Vessels != null)
                    foreach (var v in FlightGlobals.VesselsLoaded)
                        foreach (var pt in v.parts) { RestaurarDe(pt.gameObject); if (pt.internalModel != null) RestaurarDe(pt.internalModel.gameObject); }
                else if (HighLogic.LoadedSceneIsEditor && EditorLogic.fetch != null)
                    foreach (var pt in EditorLogic.fetch.ship.parts) RestaurarDe(pt.gameObject);
            }
            if (HighLogic.LoadedSceneIsEditor && pedidos.Count > 0 && Time.realtimeSinceStartup >= proximoAviso)
            {
                proximoAviso = Time.realtimeSinceStartup + 1f;
                ScreenMessages.PostScreenMessage(Tx("CarregandoTex", pedidos.Count), 1.1f, ScreenMessageStyle.LOWER_CENTER);
            }
        }

        static Texture2D Decodificar(Pronto p)
        {
            var img = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            img.LoadImage(p.imagem);
            if (p.r.normal) { var n = GameDatabase.BitmapToUnityNormalMap(img); Destroy(img); img = n; }
            img.Compress(false);
            // guarda já comprimida: da próxima vez carrega como um DDS
            try
            {
                var raw = img.GetRawTextureData();
                int w = img.width, h = img.height, f = (int)img.format; bool mips = img.mipmapCount > 1; var destino = p.cache;
                System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        using (var bw = new BinaryWriter(File.Create(destino + ".tmp")))
                        { bw.Write(0x544D504F); bw.Write(w); bw.Write(h); bw.Write(f); bw.Write(mips); bw.Write(raw.Length); bw.Write(raw); }
                        File.Delete(destino); File.Move(destino + ".tmp", destino);
                    }
                    catch { }
                });
            }
            catch { }
            img.Apply(false, true);
            return img;
        }

        static bool LerCache(Pronto p)
        {
            if (!File.Exists(p.cache)) return false;
            try
            {
                using (var br = new BinaryReader(File.OpenRead(p.cache)))
                {
                    if (br.ReadInt32() != 0x544D504F) return false;
                    p.w = br.ReadInt32(); p.h = br.ReadInt32(); p.f = (TextureFormat)br.ReadInt32(); p.mips = br.ReadBoolean();
                    p.dados = br.ReadBytes(br.ReadInt32());
                    return true;
                }
            }
            catch { return false; }
        }

        static void Concluir(Registro r, Texture2D t)
        {
            if (r.atual != null) { Destroy(t); return; }
            t.name = r.marcador.name; t.wrapMode = r.wrap; t.filterMode = r.filtro; t.anisoLevel = r.aniso;
            foreach (var u in r.usos) if (u.Key != null && u.Key.GetTexture(u.Value) == r.marcador) u.Key.SetTexture(u.Value, t);
            r.info.texture = t;
            r.atual = t; porMarcador.Remove(r.marcador); porOriginal[t] = r;
        }

        static int RestaurarCena()
        {
            if (marcadores.Count == 0) return 0;
            int n = 0;
            foreach (var rd in FindObjectsOfType<Renderer>())
                foreach (var m in rd.sharedMaterials)
                {
                    if (m == null) continue;
                    ids.Clear(); m.GetTexturePropertyNameIDs(ids);
                    foreach (var id in ids)
                        if (m.GetTexture(id) is Texture2D t && marcadores.TryGetValue(t, out var r))
                        {
                            if (r.atual == null) { Pedir(r, true); n++; }
                            else m.SetTexture(id, r.atual);
                        }
                }
            return n;
        }

        static void RestaurarDe(GameObject go)
        {
            if (go == null || marcadores.Count == 0) return;
            foreach (var rd in go.GetComponentsInChildren<Renderer>(true))
                foreach (var m in rd.sharedMaterials)
                {
                    if (m == null) continue;
                    ids.Clear(); m.GetTexturePropertyNameIDs(ids);
                    foreach (var id in ids)
                        if (m.GetTexture(id) is Texture2D t && marcadores.TryGetValue(t, out var r))
                        {
                            if (r.atual == null) Pedir(r, true);
                            else m.SetTexture(id, r.atual);   // cópia de material feita enquanto estava estacionada
                        }
                }
        }

        static void DepoisPartAwake(Part __instance) { if (catalogado && ativo && HighLogic.LoadedScene != GameScenes.LOADING) RestaurarDe(__instance.gameObject); }
        static void DepoisInterior(Part __instance) { if (catalogado && ativo && __instance.internalModel != null) RestaurarDe(__instance.internalModel.gameObject); }
        static void DepoisGetTexture(ref Texture2D __result)
        {
            if (__result != null && porMarcador.TryGetValue(__result, out var r)) { Pedir(r, true); varrer = true; }
        }

        /// <summary>Lê um DDS (só C#, roda na thread de fundo).</summary>
        static void LerDDS(byte[] d, Pronto p)
        {
            if (d.Length < 128 || BitConverter.ToUInt32(d, 0) != 0x20534444) throw new Exception("DDS inválido");
            p.h = BitConverter.ToInt32(d, 12); p.w = BitConverter.ToInt32(d, 16);
            int mips = Math.Max(1, BitConverter.ToInt32(d, 28));
            uint flagsPf = BitConverter.ToUInt32(d, 80), fourCC = BitConverter.ToUInt32(d, 84);
            int bits = BitConverter.ToInt32(d, 88);
            int inicio = 128;
            if ((flagsPf & 0x4) != 0)
            {
                switch (fourCC)
                {
                    case 0x31545844: p.f = TextureFormat.DXT1; break;                       // DXT1
                    case 0x35545844: p.f = TextureFormat.DXT5; break;                       // DXT5
                    case 0x31495441: case 0x55344342: p.f = TextureFormat.BC4; break;       // ATI1 / BC4U
                    case 0x32495441: case 0x55354342: p.f = TextureFormat.BC5; break;       // ATI2 / BC5U
                    case 0x30315844:                                                       // DX10
                        inicio = 148;
                        uint dxgi = BitConverter.ToUInt32(d, 128);
                        p.f = dxgi == 71 || dxgi == 72 ? TextureFormat.DXT1 : dxgi == 77 || dxgi == 78 ? TextureFormat.DXT5
                            : dxgi == 80 ? TextureFormat.BC4 : dxgi == 83 ? TextureFormat.BC5 : dxgi == 98 || dxgi == 99 ? TextureFormat.BC7
                            : throw new Exception("DXGI " + dxgi + " não suportado");
                        break;
                    default: throw new Exception("FourCC 0x" + fourCC.ToString("X") + " não suportado");
                }
            }
            else if (bits == 32) p.f = TextureFormat.BGRA32;
            else if (bits == 24) p.f = TextureFormat.RGB24;
            else throw new Exception("formato DDS não suportado");
            p.mips = mips > 1;
            p.dados = new byte[d.Length - inicio];
            Buffer.BlockCopy(d, inicio, p.dados, 0, p.dados.Length);
        }

        // ---------- utilidades ----------
        static long Bytes(Texture2D t)
        {
            float bpp;
            switch (t.format)
            {
                case TextureFormat.DXT1: case TextureFormat.BC4: bpp = 0.5f; break;
                case TextureFormat.DXT5: case TextureFormat.BC5: case TextureFormat.BC7: bpp = 1; break;
                case TextureFormat.RGB24: bpp = 3; break;
                case TextureFormat.Alpha8: bpp = 1; break;
                default: bpp = 4; break;
            }
            return (long)(t.width * (long)t.height * bpp * (t.mipmapCount > 1 ? 1.333f : 1f));
        }

        static string MB(long b) => (b / 1048576.0).ToString("F0") + " MB";
    }
}
