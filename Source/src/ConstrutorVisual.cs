using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace OPMColonias
{
    /// <summary>
    /// Parte visual do construtor de bases:
    ///  - IconesPecas: miniaturas 3D das peças (como no VAB), girando ao passar o mouse;
    ///  - ModoPosicionar: peça fantasma que encaixa nos nós livres da base (verde/vermelho), controles travados até
    ///    confirmar ou cancelar;
    ///  - Canteiros: o "molde" da obra no lugar (andaime + peça surgindo de baixo para cima + miniatura + barra),
    ///    clicável, com "Acelerar";
    ///  - Bonecos: kerbals de enfeite (sem física) andando, carregando caixas e trabalhando em volta da obra ativa.
    /// Nada disso é salvo: tudo é refeito a partir da fila de obras (OPMObras), que já vai no save.
    /// </summary>
    public static class Visual
    {
        public const int CamadaIcone = 8;   // PartsList_Icons (mesma camada dos ícones do VAB)

        public static void Camada(GameObject g, int camada)
        {
            foreach (var t in g.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = camada;
        }

        /// <summary>Copia só a parte visual de um objeto (sem física, sem scripts).</summary>
        public static GameObject CopiaVisual(GameObject origem, bool manterAnimacao = false)
        {
            bool ativo = origem.activeSelf;
            origem.SetActive(false);   // nenhum script acorda na cópia
            var g = UnityEngine.Object.Instantiate(origem);
            origem.SetActive(ativo);
            for (int passada = 0; passada < 3; passada++)
            foreach (var c in g.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c is Transform || c is MeshFilter || c is MeshRenderer || c is SkinnedMeshRenderer) continue;
                if (manterAnimacao && c is Animation) continue;
                if (c is Collider || c is Rigidbody || c is Joint || c is Behaviour || c is ParticleSystem || c is Renderer)
                {
                    if (c is Renderer && !(c is MeshRenderer || c is SkinnedMeshRenderer)) { UnityEngine.Object.DestroyImmediate(c); continue; }
                    try { UnityEngine.Object.DestroyImmediate(c); } catch { }
                }
            }
            g.SetActive(true);
            // o corpo do kerbal (e partes animadas) vem com o renderer desligado no prefab: liga e não deixa sumir pela caixa de limites
            foreach (var smr in g.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { smr.enabled = true; smr.updateWhenOffscreen = true; }
            return g;
        }

        /// <summary>Modelo visual da peça (filho "model" do prefab), na pose relativa à origem da peça.</summary>
        public static GameObject ModeloPeca(AvailablePart av)
        {
            var raiz = new GameObject("OPM_" + av.name);
            var model = av.partPrefab.transform.Find("model") ?? av.partPrefab.transform;
            var copia = CopiaVisual(model.gameObject);
            copia.transform.SetParent(raiz.transform, false);
            copia.transform.localPosition = model == av.partPrefab.transform ? Vector3.zero : model.localPosition;
            copia.transform.localRotation = model == av.partPrefab.transform ? Quaternion.identity : model.localRotation;
            copia.transform.localScale = model == av.partPrefab.transform ? Vector3.one : model.localScale;
            return raiz;
        }

        /// <summary>Limites (no espaço local de "raiz") de todas as malhas, pela caixa de cada malha (justo, não pela caixa do mundo).</summary>
        public static Bounds Limites(GameObject raiz)
        {
            var b = new Bounds(Vector3.zero, Vector3.zero); bool primeiro = true;
            var cs = new[] { new Vector3(-1, -1, -1), new Vector3(1, -1, -1), new Vector3(-1, 1, -1), new Vector3(-1, -1, 1), new Vector3(1, 1, -1), new Vector3(1, -1, 1), new Vector3(-1, 1, 1), new Vector3(1, 1, 1) };
            var para = raiz.transform.worldToLocalMatrix;
            foreach (var r in raiz.GetComponentsInChildren<Renderer>(true))
            {
                Mesh m = null;
                if (r is SkinnedMeshRenderer smr) m = smr.sharedMesh;
                else { var mf = r.GetComponent<MeshFilter>(); if (mf != null) m = mf.sharedMesh; }
                if (m == null || !r.gameObject.activeInHierarchy && !(r is SkinnedMeshRenderer)) continue;
                var mb = m.bounds; var mat = para * r.transform.localToWorldMatrix;
                foreach (var c in cs)
                {
                    var p = mat.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, c));
                    if (primeiro) { b = new Bounds(p, Vector3.zero); primeiro = false; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        /// <summary>Os maiores objetos do interior (IVA) da peça, como cópias visuais na camada do mundo.</summary>
        public static List<GameObject> ObjetosInternos(AvailablePart av, int max)
        {
            var saida = new List<GameObject>();
            var nome = av.internalConfig?.GetValue("name");
            if (string.IsNullOrEmpty(nome)) return saida;
            var cfg = GameDatabase.Instance.GetConfigNodes("INTERNAL").FirstOrDefault(n => n.GetValue("name") == nome);
            if (cfg == null) { Debug.Log($"[OPM Construção] interior {nome} não encontrado"); return saida; }
            var vistos = new HashSet<string>();
            var candidatos = new List<KeyValuePair<float, GameObject>>();
            foreach (var pn in cfg.GetNodes("PROP"))
            {
                var pnome = pn.GetValue("name");
                if (string.IsNullOrEmpty(pnome) || !vistos.Add(pnome)) continue;
                var prop = PartLoader.Instance.internalProps.FirstOrDefault(x => x != null && x.propName == pnome);
                if (prop == null) continue;
                var g = CopiaVisual(prop.gameObject);
                Camada(g, 0);
                if (pn.HasValue("scale")) g.transform.localScale = KSPUtil.ParseVector3(pn.GetValue("scale"));
                var b = Limites(g);
                float tam = b.size.magnitude;
                if (tam < 0.45f || tam > 4f) { UnityEngine.Object.Destroy(g); continue; }
                candidatos.Add(new KeyValuePair<float, GameObject>(tam, g));
            }
            foreach (var kv in candidatos.OrderByDescending(x => x.Key)) { if (saida.Count < max) saida.Add(kv.Value); else UnityEngine.Object.Destroy(kv.Value); }
            Debug.Log($"[OPM Construção] interior {nome}: {cfg.GetNodes("PROP").Length} objetos, {vistos.Count} tipos, {saida.Count} usados");
            return saida;
        }

        /// <summary>Põe o objeto apoiado no terreno abaixo de "ponto" (raio na direção do centro do planeta), girado em "yaw".</summary>
        public static void Assentar(GameObject g, Vector3 ponto, Vector3 cima, float yaw)
        {
            var frente = Vector3.ProjectOnPlane(Vector3.forward, cima); if (frente.sqrMagnitude < 1e-4f) frente = Vector3.ProjectOnPlane(Vector3.right, cima);
            g.transform.rotation = Quaternion.AngleAxis(yaw, cima) * Quaternion.LookRotation(frente.normalized, cima);
            var chao = ponto;
            if (Physics.Raycast(ponto + cima * 50f, -cima, out var hit, 150f, 1 << 15, QueryTriggerInteraction.Ignore)) chao = hit.point;
            g.transform.position = chao;
            var lb = Limites(g);   // no espaço local: baixa até a base tocar o chão
            g.transform.position = chao - g.transform.TransformVector(new Vector3(0, lb.min.y, 0));
        }

        static Shader translucido;
        public static Material Fantasma(Color cor)
        {
            if (translucido == null) translucido = Shader.Find("KSP/Alpha/Unlit Transparent") ?? Shader.Find("KSP/Alpha/Translucent") ?? Shader.Find("Unlit/Transparent");
            var m = new Material(translucido);
            m.color = cor;
            if (m.HasProperty("_Color")) m.SetColor("_Color", cor);
            return m;
        }

        static MaterialPropertyBlock bloco;
        /// <summary>Realce do VAB: textura real com contorno colorido (_RimColor dos shaders do KSP) e um pouco transparente.</summary>
        public static void Tingir(GameObject g, Color cor, float opacidade)
        {
            if (bloco == null) bloco = new MaterialPropertyBlock();
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
            {
                r.GetPropertyBlock(bloco);
                bloco.SetColor("_RimColor", cor); bloco.SetFloat("_RimFalloff", 1.2f); bloco.SetFloat("_Opacity", opacidade);
                bloco.SetColor("_TemperatureColor", new Color(cor.r, cor.g, cor.b, 0.12f));
                r.SetPropertyBlock(bloco);
            }
        }

        public static void Pintar(GameObject g, Material m)
        {
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
                r.sharedMaterials = Enumerable.Repeat(m, Math.Max(1, r.sharedMaterials.Length)).ToArray();
        }

        static Material metal;
        public static Material Metal()
        {
            if (metal != null) return metal;
            foreach (var nome in new[] { "trussPiece1x", "strutCube", "structuralIBeam1" })
            {
                var r = PartLoader.getPartInfoByName(nome)?.partPrefab?.GetComponentInChildren<MeshRenderer>(true);
                if (r != null && r.sharedMaterial != null) { metal = new Material(r.sharedMaterial); return metal; }
            }
            metal = new Material(Shader.Find("KSP/Diffuse") ?? Shader.Find("Diffuse")) { color = new Color(0.55f, 0.55f, 0.58f) };
            return metal;
        }

        static Material madeira;
        public static Material Caixa()
        {
            if (madeira != null) return madeira;
            madeira = new Material(Shader.Find("KSP/Diffuse") ?? Shader.Find("Diffuse")) { color = new Color(0.62f, 0.45f, 0.25f) };
            return madeira;
        }

        public static GameObject Barra(Transform pai, Vector3 a, Vector3 b, float esp, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
            g.GetComponent<Renderer>().sharedMaterial = m;
            g.transform.SetParent(pai, false);
            g.transform.localPosition = (a + b) / 2;
            var d = b - a;
            g.transform.localRotation = d.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(d.normalized, Mathf.Abs(Vector3.Dot(d.normalized, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up) : Quaternion.identity;
            g.transform.localScale = new Vector3(esp, esp, d.magnitude + esp);
            return g;
        }
    }

    /// <summary>Miniaturas das peças, desenhadas com o modelo de ícone do jogo (o mesmo do VAB).</summary>
    public class IconesPecas
    {
        const int Tam = 128;
        readonly Dictionary<string, RenderTexture> cache = new Dictionary<string, RenderTexture>();
        Camera cam; Light luz; GameObject palco;
        GameObject girando; string girandoNome; float angulo;

        void Preparar()
        {
            if (cam != null) return;
            palco = new GameObject("OPM_IconesPalco");
            palco.transform.position = new Vector3(0, -20000, 0);
            UnityEngine.Object.DontDestroyOnLoad(palco);
            cam = new GameObject("OPM_IconesCamera").AddComponent<Camera>();
            cam.transform.SetParent(palco.transform, false);
            cam.enabled = false; cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f); cam.cullingMask = 1 << Visual.CamadaIcone;
            cam.nearClipPlane = 0.01f; cam.farClipPlane = 200f;
            luz = new GameObject("OPM_IconesLuz").AddComponent<Light>();
            luz.transform.SetParent(palco.transform, false);
            luz.type = LightType.Directional; luz.intensity = 1.1f; luz.cullingMask = 1 << Visual.CamadaIcone;
            luz.transform.rotation = Quaternion.Euler(35, -35, 0);
        }

        GameObject Montar(AvailablePart av)
        {
            var origem = av.iconPrefab != null ? av.iconPrefab : av.partPrefab.gameObject;
            var g = Visual.CopiaVisual(origem);
            g.transform.SetParent(palco.transform, false);
            g.transform.localPosition = Vector3.zero;
            g.transform.localScale = Vector3.one;
            if (av.iconPrefab == null)
            {   // sem ícone pronto: normaliza pelo tamanho
                var lb = Visual.Limites(g); float m = Mathf.Max(lb.size.x, Mathf.Max(lb.size.y, lb.size.z));
                if (m > 1e-3f) g.transform.localScale = Vector3.one / m;
            }
            Visual.Camada(g, Visual.CamadaIcone);
            return g;
        }

        void Desenhar(GameObject g, RenderTexture rt, float giro)
        {
            // como o VAB: inclinado 15°, girando no próprio eixo, enquadramento fixo do cubo unitário
            g.transform.localPosition = Vector3.zero;
            g.transform.localRotation = Quaternion.Euler(-15, giro, 0);
            cam.orthographicSize = 0.62f;
            cam.transform.localPosition = new Vector3(0, 0, -5f);
            cam.transform.localRotation = Quaternion.identity;
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 20f;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
        }

        /// <summary>Textura do ícone; o ícone em "animar" gira a cada chamada.</summary>
        public Texture Icone(AvailablePart av, bool animar)
        {
            Preparar();
            if (!cache.TryGetValue(av.name, out var rt) || rt == null || !rt.IsCreated())
            {
                rt = new RenderTexture(Tam, Tam, 16, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
                rt.Create();
                cache[av.name] = rt;
                var g = Montar(av);
                try { Desenhar(g, rt, 30); } finally { UnityEngine.Object.DestroyImmediate(g); }
            }
            if (animar)
            {
                if (girandoNome != av.name) { if (girando != null) UnityEngine.Object.Destroy(girando); girando = Montar(av); girandoNome = av.name; angulo = 30; }
                angulo += 90 * Time.unscaledDeltaTime;
                girando.SetActive(true);
                Desenhar(girando, rt, angulo);
                girando.SetActive(false);
            }
            return rt;
        }

        public void Limpar()
        {
            foreach (var rt in cache.Values) if (rt != null) { rt.Release(); UnityEngine.Object.Destroy(rt); }
            cache.Clear();
            if (girando != null) UnityEngine.Object.Destroy(girando);
            girando = null; girandoNome = null;
            if (palco != null) UnityEngine.Object.Destroy(palco);
            cam = null; luz = null; palco = null;
        }
    }

    /// <summary>Modo posicionar: fantasma da peça encaixando nos nós livres da base, como no VAB.</summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class ModoPosicionar : MonoBehaviour
    {
        const string Trava = "OPM_Construcao";
        static ModoPosicionar inst;
        public static bool Ativo { get { return inst != null && inst.av != null; } }

        AvailablePart av; Vessel nave;
        GameObject fantasma; Material verde, vermelho;
        List<AttachNode> nosOrigem = new List<AttachNode>();
        int idxNo; float giro;
        string aviso = "";
        bool camNaPeca;
        int modo = 1;                                  // 1 = mover, 2 = ajustar posição, 3 = girar (como no VAB)
        Vector3 desloc;                                // ajuste fino, no espaço da peça da base
        Quaternion giroExtra = Quaternion.identity;    // giro extra, no espaço da peça da base
        AttachNode ultimoNo;
        Part alvo; AttachNode noAlvo; bool valido; bool fixo;

        void Awake() { inst = this; }
        void OnDestroy() { Sair(); if (inst == this) inst = null; }

        public static void Iniciar(Vessel v, AvailablePart peca)
        {
            if (inst == null) return;
            inst.Sair();
            inst.nave = v; inst.av = peca;
            inst.nosOrigem = peca.partPrefab.attachNodes.Where(n => n.nodeType == AttachNode.NodeType.Stack).ToList();
            if (inst.nosOrigem.Count == 0) { ScreenMessages.PostScreenMessage("Essa peça não tem nó de encaixe: use a planta.", 5f); inst.av = null; return; }
            inst.idxNo = 0; inst.giro = 0; inst.fixo = false;
            inst.fantasma = Visual.ModeloPeca(peca);
            foreach (var col in inst.fantasma.GetComponentsInChildren<Collider>(true)) Destroy(col);
            Visual.Tingir(inst.fantasma, Color.red, 0.8f);
            inst.CriarMarcadores();
            InputLockManager.SetControlLock(ControlTypes.ALL_SHIP_CONTROLS | ControlTypes.ACTIONS_ALL | ControlTypes.STAGING | ControlTypes.THROTTLE
                | ControlTypes.EVA_INPUT | ControlTypes.TIMEWARP | ControlTypes.MAP_TOGGLE | ControlTypes.VESSEL_SWITCHING | ControlTypes.PAUSE, Trava);
            ScreenMessages.PostScreenMessage("Modo construção: a peça segue o mouse e gruda nas bolinhas verdes • 1 mover, 2 ajustar posição, 3 girar (W/A/S/D, Shift = fino) • Q/E gira, R troca o encaixe • clique abre V/X • botão direito move a câmera • Esc cancela", 10f, ScreenMessageStyle.UPPER_CENTER);
        }

        readonly List<KeyValuePair<AttachNode, GameObject>> marcadores = new List<KeyValuePair<AttachNode, GameObject>>();
        Material matMarcador, matMarcadorAtivo;

        void CriarMarcadores()
        {
            if (matMarcador == null) { matMarcador = Visual.Fantasma(new Color(0.3f, 1f, 0.4f, 0.55f)); matMarcadorAtivo = Visual.Fantasma(new Color(1f, 1f, 0.3f, 0.85f)); }
            foreach (var p in nave.parts)
                foreach (var n in p.attachNodes)
                {
                    if (n.nodeType != AttachNode.NodeType.Stack || n.attachedPart != null) continue;
                    var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(g.GetComponent<Collider>());
                    g.GetComponent<Renderer>().sharedMaterial = matMarcador;
                    g.transform.SetParent(p.transform, false); g.transform.localPosition = n.position;
                    g.transform.localScale = Vector3.one * Mathf.Clamp(n.size * 0.25f + 0.2f, 0.2f, 0.6f);
                    marcadores.Add(new KeyValuePair<AttachNode, GameObject>(n, g));
                }
        }

        void Sair()
        {
            foreach (var mk in marcadores) if (mk.Value != null) Destroy(mk.Value);
            marcadores.Clear();
            FocarCamera(false);
            InputLockManager.RemoveControlLock(Trava);
            if (fantasma != null) Destroy(fantasma);
            fantasma = null; av = null; alvo = null; noAlvo = null; fixo = false;
        }

        Obra ObraAtual()
        {
            return new Obra { Peca = av.name, Alvo = alvo != null ? alvo.persistentId : 0, NoAlvo = noAlvo?.id, NoOrigem = nosOrigem[idxNo].id, Giro = giro, Custo = JanelaObras.Custo(av), Avancado = MetaisRaros.ParteAvancada(av), Prioridade = ConfigConstrucao.PrioridadePadrao };
        }

        /// <summary>Obra com a pose exata do fantasma (inclui ajustes de posição/giro dos modos 2 e 3).</summary>
        Obra ObraFinal()
        {
            var o = ObraAtual();
            if (alvo == null || fantasma == null) return o;
            var inv = Quaternion.Inverse(alvo.transform.rotation);
            o.Relativo = true;
            o.PosRel = inv * (fantasma.transform.position - alvo.transform.position);
            o.RotRel = inv * fantasma.transform.rotation;
            return o;
        }

        /// <summary>Para o teste da bancada: encaixa direto num nó.</summary>
        public static bool MarcarNo(Part p, AttachNode no)
        {
            if (!Ativo) return false;
            inst.alvo = p; inst.noAlvo = no; inst.Posicionar(); inst.fixo = inst.valido;
            return inst.valido;
        }

        public static bool Confirmar()
        {
            if (!Ativo || !inst.fixo || !inst.valido) return false;
            var m = inst.nave.FindVesselModuleImplementing<OPMObras>();
            if (m == null) return false;
            var o = inst.ObraFinal();
            if (m.Fila.Any(x => x.Alvo == o.Alvo && x.NoAlvo == o.NoAlvo)) { ScreenMessages.PostScreenMessage("Já existe obra nesse nó.", 4f); return false; }
            m.Fila.Add(o);
            ScreenMessages.PostScreenMessage($"Obra iniciada: {inst.av.title}", 4f);
            inst.Sair();
            return true;
        }

        void Posicionar()
        {
            if (alvo == null || noAlvo == null) return;
            var o = ObraAtual();
            if (!KISPonte.Pose(o, alvo, av, out var pos, out var rot, out _)) { valido = false; return; }
            if (noAlvo != ultimoNo) { desloc = Vector3.zero; giroExtra = Quaternion.identity; ultimoNo = noAlvo; }
            // ajustes: giro em volta do ponto de encaixe e deslocamento, no espaço da peça da base
            var pivo = alvo.transform.TransformPoint(noAlvo.position);
            var gMundo = alvo.transform.rotation * giroExtra * Quaternion.Inverse(alvo.transform.rotation);
            rot = gMundo * rot; pos = pivo + gMundo * (pos - pivo) + alvo.transform.TransformVector(desloc);
            fantasma.transform.SetPositionAndRotation(pos, rot);
            bool bate = Bate(alvo);
            aviso = bate && motivo != "chão" ? "encosta em " + motivo : "";
            valido = noAlvo.attachedPart == null && !(bate && motivo == "chão");
            Visual.Tingir(fantasma, valido ? Color.green : Color.red, 0.8f);
            foreach (var mk in marcadores) if (mk.Value != null) mk.Value.GetComponent<Renderer>().sharedMaterial = mk.Key == noAlvo ? matMarcadorAtivo : matMarcador;
        }

        /// <summary>O fantasma bate no chão ou em outra peça (fora a do encaixe)?</summary>
        public static string motivo = "";
        bool Bate(Part excecao)
        {
            motivo = "";
            var b = Visual.Limites(fantasma);
            var centro = fantasma.transform.TransformPoint(b.center);
            var meio = Vector3.Scale(b.extents, fantasma.transform.lossyScale) * 0.85f;
            // chão: com a caixa quase inteira; outras peças: só se entrar bem no meio delas (encostar é normal em bases)
            if (Physics.OverlapBox(centro, meio * 0.8f, fantasma.transform.rotation, 1 << 15, QueryTriggerInteraction.Ignore).Length > 0) { motivo = "chão"; return true; }
            foreach (var h in Physics.OverlapBox(centro, meio * 0.55f, fantasma.transform.rotation, 1 << 0, QueryTriggerInteraction.Ignore))
            {
                var p = h.GetComponentInParent<Part>();
                if (p == null || p == excecao || p.vessel != nave) continue;
                if (excecao != null && (p == excecao.parent || p.parent == excecao)) continue;
                motivo = p.partInfo.title; return true;
            }
            return false;
        }

        Rect botaoV, botaoX;   // V e X no centro da peça (tela), como os botões do rastreador de objetos

        /// <summary>Nó livre da base mais perto do mouse (na tela), até 70 px.</summary>
        bool NoPerto(Camera cam, out Part p0, out AttachNode n0)
        {
            p0 = null; n0 = null; float melhor = 70f; Vector2 mouse = Input.mousePosition;
            foreach (var p in nave.parts)
                foreach (var n in p.attachNodes)
                {
                    if (n.nodeType != AttachNode.NodeType.Stack || n.attachedPart != null) continue;
                    var sp = cam.WorldToScreenPoint(p.transform.TransformPoint(n.position));
                    if (sp.z <= 0) continue;
                    float d = Vector2.Distance(mouse, sp);
                    if (d < melhor) { melhor = d; p0 = p; n0 = n; }
                }
            return p0 != null;
        }

        bool MouseNosBotoes()
        {
            var m = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            return fixo && (botaoV.Contains(m) || botaoX.Contains(m));
        }

        int fecharPausa;   // quadros em que ainda fecha o menu de pausa aberto pelo mesmo Esc

        static bool SobreUI()
        {
            try { return UnityEngine.EventSystems.EventSystem.current != null && UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject(); } catch { return false; }
        }

        /// <summary>Como no VAB: a câmera gira e aproxima em volta da peça marcada; ao sair volta para a base.</summary>
        void FocarCamera(bool naPeca)
        {
            try
            {
                if (naPeca && alvo != null) { FlightCamera.SetTarget(alvo); camNaPeca = true; }
                else if (camNaPeca && FlightGlobals.ActiveVessel != null) { FlightCamera.SetTarget(FlightGlobals.ActiveVessel); camNaPeca = false; }
            }
            catch (Exception e) { Debug.Log("[OPM Construção] câmera: " + e.Message); }
        }

        void LateUpdate()
        {
            if (fecharPausa > 0) { fecharPausa--; try { if (PauseMenu.isOpen) PauseMenu.Close(); } catch { } }
        }

        void Update()
        {
            if (av == null) return;
            if (nave == null || nave != FlightGlobals.ActiveVessel) { Sair(); return; }
            if (Input.GetKeyDown(KeyCode.Escape)) { Sair(); fecharPausa = 5; ScreenMessages.PostScreenMessage("Construção cancelada.", 3f); return; }
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool mudou = false;
            if (Input.GetKeyDown(KeyCode.Alpha1)) modo = 1;
            if (Input.GetKeyDown(KeyCode.Alpha2)) modo = 2;
            if (Input.GetKeyDown(KeyCode.Alpha3)) modo = 3;
            if (Input.GetKeyDown(KeyCode.Q)) { giro -= shift ? 15 : 90; mudou = true; }
            if (Input.GetKeyDown(KeyCode.E)) { giro += shift ? 15 : 90; mudou = true; }
            if (Input.GetKeyDown(KeyCode.R)) { idxNo = (idxNo + 1) % nosOrigem.Count; mudou = true; }

            var cam = FlightCamera.fetch?.mainCamera;
            if (cam == null) return;
            if (alvo != null && (modo == 2 || modo == 3))
            {
                var cima = (alvo.transform.position - nave.mainBody.position).normalized;
                var frente = Vector3.ProjectOnPlane(cam.transform.forward, cima).normalized;
                var direita = Vector3.Cross(cima, frente);
                float h = (Input.GetKeyDown(KeyCode.D) ? 1 : 0) - (Input.GetKeyDown(KeyCode.A) ? 1 : 0);
                float v = (Input.GetKeyDown(KeyCode.W) ? 1 : 0) - (Input.GetKeyDown(KeyCode.S) ? 1 : 0);
                if (h != 0 || v != 0)
                {
                    if (modo == 2)
                    {   // desloca no chão, relativo à câmera
                        var passo = shift ? 0.02f : 0.1f;
                        desloc += alvo.transform.InverseTransformVector((direita * h + frente * v) * passo);
                    }
                    else
                    {   // gira: W/S em volta do eixo lateral da câmera, A/D em volta do "cima" do planeta
                        float graus = shift ? 5f : 15f;
                        var g = Quaternion.AngleAxis(-h * graus, cima) * Quaternion.AngleAxis(v * graus, direita);
                        giroExtra = Quaternion.Inverse(alvo.transform.rotation) * g * alvo.transform.rotation * giroExtra;
                    }
                    mudou = true;
                }
            }

            if (fixo)
            {
                // a peça fica no nó (como no VAB); clicar perto de outro nó muda de lugar; botão direito fica para a câmera
                if (mudou) Posicionar();
                if (modo == 1 && Input.GetMouseButtonDown(0) && !MouseNosBotoes() && NoPerto(cam, out var pn, out var nn) && nn != noAlvo)
                { alvo = pn; noAlvo = nn; Posicionar(); }
                return;
            }

            if (NoPerto(cam, out var p0, out var n0)) { alvo = p0; noAlvo = n0; Posicionar(); fantasma.SetActive(true); }
            else
            {
                alvo = null; noAlvo = null; valido = false;
                Visual.Tingir(fantasma, Color.red, 0.6f);
                var raio = cam.ScreenPointToRay(Input.mousePosition);
                if (Physics.Raycast(raio, out var hit, 500f, (1 << 0) | (1 << 15))) fantasma.transform.position = hit.point;
                else fantasma.transform.position = raio.GetPoint(30f);
            }
            if (Input.GetMouseButtonDown(0) && !MouseNosBotoes())
            {
                if (alvo != null) { fixo = true; FocarCamera(true); }
                else ScreenMessages.PostScreenMessage("Leve a peça até uma bolinha verde (nó livre da base).", 3f);
            }
        }

        void OnGUI()
        {
            if (av == null) return;
            GUI.skin = HighLogic.Skin;
            var cam = FlightCamera.fetch?.mainCamera;
            if (!fixo || cam == null)
            {
                GUI.Label(new Rect(Input.mousePosition.x + 18, Screen.height - Input.mousePosition.y + 10, 460, 60),
                    $"{av.title} • {new Obra { Custo = JanelaObras.Custo(av), Avancado = MetaisRaros.ParteAvancada(av) }.TextoCusto()}\nModo {modo}: {(modo == 1 ? "mover" : modo == 2 ? "ajustar posição (W/A/S/D)" : "girar (W/S/A/D)")} • Q/E gira • R troca encaixe ({nosOrigem[idxNo].id}) • clique: confirmar • Esc cancela");
                return;
            }
            // V e X no centro de onde a peça vai ficar
            var b = Visual.Limites(fantasma);
            var sp = cam.WorldToScreenPoint(fantasma.transform.TransformPoint(b.center));
            if (sp.z <= 0) return;
            float x = sp.x, y = Screen.height - sp.y;
            var rotulo = new GUIStyle(GUI.skin.box) { fontSize = 12 };
            var txt = $"{av.title} • {new Obra { Custo = JanelaObras.Custo(av), Avancado = MetaisRaros.ParteAvancada(av) }.TextoCusto()} • modo {modo} (1 mover, 2 posição, 3 girar)" + (!valido ? "  (bate no chão: ajuste com 2/3 ou escolha outro nó)" : aviso.Length > 0 ? "  (" + aviso + ")" : "");
            var tam = rotulo.CalcSize(new GUIContent(txt));
            GUI.Box(new Rect(x - tam.x / 2, y - 62, tam.x + 6, tam.y + 2), txt, rotulo);
            botaoV = new Rect(x - 46, y - 20, 40, 40); botaoX = new Rect(x + 6, y - 20, 40, 40);
            var estilo = new GUIStyle(GUI.skin.button) { fontSize = 22, fontStyle = FontStyle.Bold };
            var cor = GUI.backgroundColor;
            GUI.backgroundColor = valido ? new Color(0.3f, 1f, 0.3f) : Color.gray;
            if (GUI.Button(botaoV, "V", estilo) && valido) Confirmar();
            GUI.backgroundColor = new Color(1f, 0.35f, 0.3f);
            if (av != null && GUI.Button(botaoX, "X", estilo)) { Sair(); ScreenMessages.PostScreenMessage("Construção cancelada.", 3f); }
            GUI.backgroundColor = cor;
        }
    }

    /// <summary>Contorno do andaime no chão: centro e dois eixos horizontais (no espaço local da raiz) e meias medidas.</summary>
    public class Pegada
    {
        public Transform Raiz; public Vector3 CentroL, E1L, E2L; public float A1, A2;
        public Vector3 Centro { get { return Raiz.TransformPoint(CentroL); } }
        public Vector3 E1 { get { return Raiz.TransformDirection(E1L).normalized; } }
        public Vector3 E2 { get { return Raiz.TransformDirection(E2L).normalized; } }
        public Vector3 Ponto(float u, float w) { return Centro + E1 * u + E2 * w; }
        public float Area { get { return 4 * A1 * A2; } }

        public static Pegada De(Transform raiz, Vector3 cc, Vector3 e, Vector3 cima)
        {
            var e1 = Vector3.ProjectOnPlane(raiz.forward, cima); if (e1.sqrMagnitude < 1e-3f) e1 = Vector3.ProjectOnPlane(raiz.right, cima);
            e1.Normalize(); var e2 = Vector3.Cross(cima, e1);
            var centroMundo = raiz.TransformPoint(cc);
            float a1 = 0, a2 = 0;
            foreach (var sx in new[] { -1f, 1f }) foreach (var sy in new[] { -1f, 1f }) foreach (var sz in new[] { -1f, 1f })
            {
                var p = raiz.TransformPoint(cc + new Vector3(e.x * sx, e.y * sy, e.z * sz)) - centroMundo;
                a1 = Mathf.Max(a1, Mathf.Abs(Vector3.Dot(p, e1))); a2 = Mathf.Max(a2, Mathf.Abs(Vector3.Dot(p, e2)));
            }
            return new Pegada { Raiz = raiz, CentroL = raiz.InverseTransformPoint(centroMundo), E1L = raiz.InverseTransformDirection(e1), E2L = raiz.InverseTransformDirection(e2), A1 = a1, A2 = a2 };
        }
    }

    /// <summary>
    /// Canteiros: o molde de cada obra da fila, no lugar onde a peça vai ficar. Obras vizinhas, alinhadas ou paralelas,
    /// cujos andaimes quase se tocam viram um canteiro só (um andaime em volta das duas); cruzadas ou só encostando
    /// pelas pontas ficam separadas. Os kerbals de enfeite são de cada grupo e mudam de grupo andando quando a divisão
    /// de kerbals entre as obras muda.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class Canteiros : MonoBehaviour
    {
        class Canteiro
        {
            public Obra Obra; public Vessel Nave; public GameObject Raiz;
            public TextMesh Texto; public Transform BarraCheia; public float Largura;
            public Bounds B; public BoxCollider Clique;
            public Pegada Pegada; public float Topo, Base0, Esp;
            public List<Vector3> ItensL = new List<Vector3>();   // no espaço da Raiz
            public Grupo Grupo;
        }

        class Grupo
        {
            public List<Canteiro> M = new List<Canteiro>();
            public Vessel Nave; public GameObject Raiz; public Pegada Pg; public Bonecos Bonecos;
        }

        static Canteiros inst;
        readonly List<Canteiro> lista = new List<Canteiro>();
        readonly List<Grupo> grupos = new List<Grupo>();
        bool sujo;
        float proximaChecagem;
        Canteiro aberto; Rect janela = new Rect(200, 200, 420, 250);
        Obra acelerando;

        void Awake() { inst = this; }
        void OnDestroy()
        {
            foreach (var g in grupos) DestruirGrupo(g, null);
            grupos.Clear();
            foreach (var c in lista) if (c.Raiz != null) Destroy(c.Raiz);
            lista.Clear(); if (inst == this) inst = null;
        }

        public static int Quantos { get { return inst?.lista.Count ?? 0; } }
        /// <summary>Refaz os andaimes (ex.: mudou a opção de unir canteiros).</summary>
        public static void Refazer() { if (inst != null) inst.sujo = true; }
        public static int QuantosGrupos { get { return inst?.grupos.Count ?? 0; } }
        public static int QuantosBonecos { get { return inst?.grupos.Sum(g => g.Bonecos?.Quantidade ?? 0) ?? 0; } }

        static Vector3 Cima(Vessel v, Vector3 p) { return (p - v.mainBody.position).normalized; }

        Canteiro Criar(Vessel v, Obra o)
        {
            var av = PartLoader.getPartInfoByName(o.Peca);
            var alvo = v.parts.FirstOrDefault(p => p.persistentId == o.Alvo);
            if (av == null || alvo == null) return null;
            if (!KISPonte.Pose(o, alvo, av, out var pos, out var rot, out _)) return null;
            var c = new Canteiro { Obra = o, Nave = v };
            c.Raiz = new GameObject("OPM_Canteiro_" + av.name);
            c.Raiz.transform.SetPositionAndRotation(pos, rot);
            c.Raiz.transform.SetParent(alvo.transform, true);

            // só o tamanho da peça (ela aparece de verdade quando a obra termina)
            var medida = Visual.ModeloPeca(av); medida.transform.SetParent(c.Raiz.transform, false);
            c.B = Visual.Limites(medida); Destroy(medida);

            var e = c.B.extents + Vector3.one * 0.5f; var cc = c.B.center;
            c.Esp = Mathf.Clamp(c.B.extents.magnitude * 0.03f, 0.05f, 0.18f);
            Vector3 cimaMundo = Cima(v, c.Raiz.transform.position);
            c.Pegada = Pegada.De(c.Raiz.transform, cc, e, cimaMundo);
            var pg = c.Pegada;
            float topo = 0, base0 = 0;
            foreach (var sx in new[] { -1f, 1f }) foreach (var sy in new[] { -1f, 1f }) foreach (var sz in new[] { -1f, 1f })
            {
                float h = Vector3.Dot(c.Raiz.transform.TransformPoint(cc + new Vector3(e.x * sx, e.y * sy, e.z * sz)) - pg.Centro, cimaMundo);
                topo = Mathf.Max(topo, h); base0 = Mathf.Min(base0, h);
            }
            c.Topo = topo; c.Base0 = base0;

            // itens sorteados pelo tamanho da obra, encostados nas bordas por dentro do andaime
            try
            {
                c.ItensL = Canteiros.EspalharItens(c.Raiz.transform, c.Pegada, e, cimaMundo, av, new System.Random((int)(o.Alvo ^ (uint)o.Peca.GetHashCode())))
                    .Select(x => c.Raiz.transform.InverseTransformPoint(x)).ToList();
            }
            catch (Exception ex) { Debug.Log("[OPM Construção] itens: " + ex.Message); }

            // texto e barra de progresso flutuando em cima
            var topoPlaca = new GameObject("placa").transform; topoPlaca.SetParent(c.Raiz.transform, false);
            topoPlaca.position = pg.Centro + cimaMundo * (topo + 1.2f);
            var tm = new GameObject("texto").AddComponent<TextMesh>(); tm.transform.SetParent(topoPlaca, false);
            tm.anchor = TextAnchor.LowerCenter; tm.alignment = TextAlignment.Center; tm.characterSize = 0.06f; tm.fontSize = 60;
            tm.color = Color.white; tm.transform.localPosition = new Vector3(0, 0.25f, 0);
            c.Texto = tm;
            c.Largura = Mathf.Clamp(e.x * 2f, 1.5f, 6f);
            var fundo = GameObject.CreatePrimitive(PrimitiveType.Cube); DestroyImmediate(fundo.GetComponent<Collider>());
            fundo.GetComponent<Renderer>().sharedMaterial = Visual.Fantasma(new Color(0.1f, 0.1f, 0.12f, 0.85f));
            fundo.transform.SetParent(topoPlaca, false); fundo.transform.localScale = new Vector3(c.Largura, 0.18f, 0.02f);
            var cheia = GameObject.CreatePrimitive(PrimitiveType.Cube); DestroyImmediate(cheia.GetComponent<Collider>());
            cheia.GetComponent<Renderer>().sharedMaterial = Visual.Fantasma(new Color(0.35f, 0.9f, 0.35f, 0.95f));
            cheia.transform.SetParent(topoPlaca, false); cheia.transform.localPosition = new Vector3(0, 0, -0.02f);
            c.BarraCheia = cheia.transform;

            // área clicável (camada Ignore Raycast: o jogo não pega, só o nosso raio)
            var clique = new GameObject("clique"); clique.layer = 2; clique.transform.SetParent(c.Raiz.transform, false);
            c.Clique = clique.AddComponent<BoxCollider>(); c.Clique.isTrigger = true; c.Clique.center = cc; c.Clique.size = e * 2;
            return c;
        }

        /// <summary>Os andaimes de a e b quase se tocam lado a lado (alinhados ou paralelos)?</summary>
        public static bool Juntar(Pegada a, Pegada b, Vector3 cima, float folga = 0.6f)
        {
            if (!ConfigConstrucao.UnirCanteiros) return false;
            float d = Mathf.Abs(Vector3.Dot(a.E1, b.E1));
            bool paralelas = d > 0.996f, perpendiculares = d < 0.087f;
            if (!paralelas && !perpendiculares) return false;   // cruzadas em ângulo: não junta
            float b1 = paralelas ? b.A1 : b.A2, b2 = paralelas ? b.A2 : b.A1;
            var e2 = Vector3.Cross(cima, a.E1).normalized;
            var delta = b.Centro - a.Centro;
            float du = Vector3.Dot(delta, a.E1), dw = Vector3.Dot(delta, e2);
            float folgaU = Mathf.Abs(du) - (a.A1 + b1), folgaW = Mathf.Abs(dw) - (a.A2 + b2);
            float cobreU = Mathf.Min(du + b1, a.A1) - Mathf.Max(du - b1, -a.A1);
            float cobreW = Mathf.Min(dw + b2, a.A2) - Mathf.Max(dw - b2, -a.A2);
            float menorU = 2 * Mathf.Min(a.A1, b1), menorW = 2 * Mathf.Min(a.A2, b2);
            // lado a lado: perto num eixo e cobrindo pelo menos metade do lado menor no outro (só a ponta não conta)
            if (folgaU <= folga && cobreW >= 0.5f * menorW) return true;
            if (folgaW <= folga && cobreU >= 0.5f * menorU) return true;
            return false;
        }

        void RefazerGrupos()
        {
            sujo = false;
            // os kerbals continuam existindo: vão para os grupos novos andando de onde estão
            var soltos = new List<Bonecos.Boneco>();
            foreach (var g in grupos) DestruirGrupo(g, soltos);
            grupos.Clear();
            var restam = new List<Canteiro>(lista.Where(c => c.Raiz != null));
            while (restam.Count > 0)
            {
                var g = new Grupo { Nave = restam[0].Nave };
                var abrir = new Queue<Canteiro>(); abrir.Enqueue(restam[0]); restam.RemoveAt(0);
                while (abrir.Count > 0)
                {
                    var c = abrir.Dequeue(); g.M.Add(c); c.Grupo = g;
                    var cima = Cima(c.Nave, c.Pegada.Centro);
                    for (int i = restam.Count - 1; i >= 0; i--)
                        if (restam[i].Nave == c.Nave && Juntar(c.Pegada, restam[i].Pegada, cima)) { abrir.Enqueue(restam[i]); restam.RemoveAt(i); }
                }
                MontarGrupo(g);
                grupos.Add(g);
            }
            if (grupos.Count > 0 && soltos.Count > 0)
            {   // reparte os soltos pelos grupos da mesma nave; o resto some
                foreach (var b in soltos)
                {
                    var g = b.G == null ? null : grupos.Where(x => (x.Pg.Centro - b.G.transform.position).sqrMagnitude < 150f * 150f)
                        .OrderBy(x => (x.Pg.Centro - b.G.transform.position).sqrMagnitude).FirstOrDefault();
                    if (g != null) g.Bonecos.Receber(b); else Bonecos.Apagar(b);
                }
            }
            else foreach (var b in soltos) Bonecos.Apagar(b);
        }

        void DestruirGrupo(Grupo g, List<Bonecos.Boneco> soltos)
        {
            if (g.Bonecos != null) { if (soltos != null) soltos.AddRange(g.Bonecos.Soltar()); else g.Bonecos.Destruir(); }
            if (g.Raiz != null) Destroy(g.Raiz);
        }

        void MontarGrupo(Grupo g)
        {
            var a = g.M[0];
            var cima = Cima(a.Nave, a.Pegada.Centro);
            var e1 = a.Pegada.E1; var e2 = Vector3.Cross(cima, e1).normalized; e1 = Vector3.Cross(e2, cima).normalized;
            var c0 = a.Pegada.Centro;
            float umin = float.MaxValue, umax = float.MinValue, wmin = float.MaxValue, wmax = float.MinValue, topo = float.MinValue, base0 = float.MaxValue, esp = 0.05f;
            foreach (var c in g.M)
            {
                foreach (var su in new[] { -1f, 1f }) foreach (var sw in new[] { -1f, 1f })
                {
                    var p = c.Pegada.Ponto(su * c.Pegada.A1, sw * c.Pegada.A2) - c0;
                    float u = Vector3.Dot(p, e1), w = Vector3.Dot(p, e2);
                    umin = Mathf.Min(umin, u); umax = Mathf.Max(umax, u); wmin = Mathf.Min(wmin, w); wmax = Mathf.Max(wmax, w);
                }
                float h0 = Vector3.Dot(c.Pegada.Centro - c0, cima);
                topo = Mathf.Max(topo, h0 + c.Topo); base0 = Mathf.Min(base0, h0 + c.Base0); esp = Mathf.Max(esp, c.Esp);
            }
            var centro = c0 + e1 * (umin + umax) / 2 + e2 * (wmin + wmax) / 2;
            g.Raiz = new GameObject("OPM_Andaime");
            g.Raiz.transform.SetPositionAndRotation(centro, Quaternion.LookRotation(e1, cima));
            g.Raiz.transform.SetParent(a.Raiz.transform.parent, true);
            g.Pg = new Pegada { Raiz = g.Raiz.transform, CentroL = Vector3.zero, E1L = Vector3.forward, E2L = Vector3.right, A1 = (umax - umin) / 2, A2 = (wmax - wmin) / 2 };
            Andaime(g.Raiz.transform, g.Pg, topo, base0, cima, esp);
            var itens = new List<Vector3>();
            foreach (var c in g.M) foreach (var x in c.ItensL) itens.Add(g.Raiz.transform.InverseTransformPoint(c.Raiz.transform.TransformPoint(x)));
            g.Bonecos = new Bonecos(g.Raiz.transform, g.Pg, itens, g.Nave);
        }

        /// <summary>Andaime seguindo o relevo: cada poste desce do topo da obra até o terreno daquele canto.</summary>
        static void Andaime(Transform pai, Pegada pg, float topo, float base0, Vector3 cimaMundo, float esp)
        {
            var and = new GameObject("andaime").transform; and.SetParent(pai, false);
            var m = Visual.Metal();
            var cantosU = new[] { new Vector2(-pg.A1, -pg.A2), new Vector2(pg.A1, -pg.A2), new Vector2(pg.A1, pg.A2), new Vector2(-pg.A1, pg.A2) };
            var T = new Vector3[4]; var Gd = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                T[i] = pg.Ponto(cantosU[i].x, cantosU[i].y) + cimaMundo * topo;
                Gd[i] = T[i] + cimaMundo * (base0 - topo);   // sem terreno perto: a base da obra
                if (Physics.Raycast(T[i] + cimaMundo * 2f, -cimaMundo, out var hc, (topo - base0) + 40f, 1 << 15, QueryTriggerInteraction.Ignore))
                    Gd[i] = hc.point;
            }
            System.Func<Vector3, Vector3> L = w => and.InverseTransformPoint(w);
            System.Func<int, float, Vector3> Nivel = (i, f) => Gd[i] + (T[i] - Gd[i]) * f;
            for (int i = 0; i < 4; i++) Visual.Barra(and, L(Gd[i]), L(T[i]), esp, m);
            // lados compridos (canteiro unido) ganham postes no meio, a cada ~4 m
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4; int partes = Mathf.Max(1, Mathf.RoundToInt((T[j] - T[i]).magnitude / 4f));
                for (int k = 1; k < partes; k++)
                {
                    float f = k / (float)partes;
                    var t = Vector3.Lerp(T[i], T[j], f); var gd = Vector3.Lerp(Gd[i], Gd[j], f);
                    if (Physics.Raycast(t + cimaMundo * 2f, -cimaMundo, out var hm, (topo - base0) + 40f, 1 << 15, QueryTriggerInteraction.Ignore)) gd = hm.point;
                    Visual.Barra(and, L(gd), L(t), esp * 0.9f, m);
                }
            }
            foreach (var f in new[] { 0.04f, 0.36f, 0.68f, 1f })
                for (int i = 0; i < 4; i++) Visual.Barra(and, L(Nivel(i, f)), L(Nivel((i + 1) % 4, f)), esp * 0.8f, m);
            for (int i = 0; i < 4; i += 2) Visual.Barra(and, L(Nivel(i, 0.04f)), L(Nivel(i + 1, 0.68f)), esp * 0.7f, m);
        }

        // itens por tamanho: pequenos (ferramentas), médios (caixas, guincho, broca pequena), grandes (broca, armário, interior)
        static readonly string[] Pequenos = { "KIS.wrench", "KIS.electricScrewdriver", "ELMallet", "ELSurveyStake", "KIS.evapropellant", "HexCanMetalSmall", "KAS.JS1", "KIS.snacks" };
        static readonly string[] Medios = { "MiniDrill", "KAS.W1", "KAS.TJ1", "HexCanRocketParts", "SEP.Box", "KIS.Container1", "HexCanMetal" };
        static readonly string[] Grandes = { "ELTinyAuger", "SEP.StorageShort", "HexCanRocketPartsLarge" };

        /// <summary>Sorteia e espalha os itens da obra: quantidade e tamanho pelo tamanho da obra; encostados nas bordas, sem amontoar.</summary>
        public static List<Vector3> EspalharItens(Transform raiz, Pegada pg, Vector3 e, Vector3 cima, AvailablePart av, System.Random sorte)
        {
            var saida = new List<Vector3>();
            float lx = pg.A1 * 2, lz = pg.A2 * 2, menor = Mathf.Min(lx, lz), area = lx * lz;
            int quantos = Mathf.Clamp(Mathf.RoundToInt(area / 2.5f), 2, 7) - sorte.Next(0, 2);
            float maxItem = menor * 0.4f;
            var pool = new List<string>(Pequenos);
            if (menor > 2.2f) pool.AddRange(Medios);
            if (menor > 4f) pool.AddRange(Grandes);
            var escolhidos = pool.OrderBy(x => sorte.Next()).ToList();
            var itens = new List<GameObject>();
            // caixas de material sempre entram (1 ou 2), do tamanho que cabe
            int caixas = 1 + (sorte.NextDouble() < 0.5 && quantos > 3 ? 1 : 0);
            for (int i = 0; i < caixas; i++)
            {
                var cx = GameObject.CreatePrimitive(PrimitiveType.Cube); DestroyImmediate(cx.GetComponent<Collider>());
                cx.GetComponent<Renderer>().sharedMaterial = Visual.Caixa();
                cx.transform.localScale = Vector3.one * Mathf.Min(0.3f + (float)sorte.NextDouble() * 0.25f, maxItem);
                itens.Add(cx);
            }
            if (menor > 2.5f && sorte.NextDouble() < 0.6)
            {
                try { var interno = Visual.ObjetosInternos(av, 1).FirstOrDefault(); if (interno != null) itens.Add(interno); } catch { }
            }
            foreach (var nome in escolhidos)
            {
                if (itens.Count >= quantos) break;
                var kav = PartLoader.getPartInfoByName(nome); if (kav == null) continue;
                GameObject g = null;
                try { g = Visual.ModeloPeca(kav); } catch { }
                if (g == null) continue;
                var lb = Visual.Limites(g);
                if (Mathf.Max(lb.size.x, lb.size.z) > maxItem || lb.size.y > e.y * 2) { Destroy(g); continue; }
                itens.Add(g);
            }
            // posições: colados no andaime pelo lado de dentro (às vezes um no centro), sem sobrepor
            float ax = pg.A1, az = pg.A2;
            var ocupados = new List<KeyValuePair<Vector3, float>>();
            bool centroUsado = false;
            foreach (var g in itens)
            {
                var lb = Visual.Limites(g);
                float raio = Mathf.Max(lb.extents.x, lb.extents.z) + 0.05f;
                Vector3 escolha = pg.Centro; bool achou = false;
                for (int t = 0; t < 24 && !achou; t++)
                {
                    float u, w;
                    if (!centroUsado && itens.Count > 3 && sorte.NextDouble() < 0.15) { u = (float)(sorte.NextDouble() - 0.5) * ax * 0.5f; w = (float)(sorte.NextDouble() - 0.5) * az * 0.5f; }
                    else
                    {
                        int lado = sorte.Next(4); float k = (float)(sorte.NextDouble() * 2 - 1);
                        float bx = Mathf.Max(0.05f, ax - raio - 0.12f), bz = Mathf.Max(0.05f, az - raio - 0.12f);
                        u = lado == 0 ? -bx : lado == 1 ? bx : k * bx * 0.9f; w = lado == 2 ? -bz : lado == 3 ? bz : k * bz * 0.9f;
                    }
                    var p = pg.Ponto(u, w);
                    if (ocupados.All(o => (o.Key - p).magnitude > o.Value + raio)) { escolha = p; achou = true; if (Mathf.Abs(u) < ax * 0.4f && Mathf.Abs(w) < az * 0.4f) centroUsado = true; }
                }
                if (!achou) { Destroy(g); continue; }
                ocupados.Add(new KeyValuePair<Vector3, float>(escolha, raio));
                Visual.Assentar(g, escolha, cima, (float)sorte.NextDouble() * 360f);
                g.transform.SetParent(raiz, true);
                saida.Add(g.transform.position);
            }
            return saida;
        }

        void Update()
        {
            if (Time.time >= proximaChecagem)
            {
                proximaChecagem = Time.time + 0.5f;
                var vistos = new HashSet<Obra>();
                foreach (var v in FlightGlobals.VesselsLoaded)
                {
                    var m = v.FindVesselModuleImplementing<OPMObras>();
                    if (m == null) continue;
                    foreach (var o in m.Fila)
                    {
                        vistos.Add(o);
                        if (lista.Any(x => x.Obra == o)) continue;
                        if (o.Pronta) continue;
                        var novo = Criar(v, o);
                        if (novo != null) { lista.Add(novo); sujo = true; }
                    }
                }
                for (int i = lista.Count - 1; i >= 0; i--)
                    if (!vistos.Contains(lista[i].Obra) || lista[i].Raiz == null || lista[i].Obra.Pronta)
                    {
                        if (aberto == lista[i]) aberto = null;
                        if (lista[i].Raiz != null) Destroy(lista[i].Raiz);
                        lista.RemoveAt(i); sujo = true;
                    }
                if (sujo) RefazerGrupos();
                else if (lista.Count == 0 && grupos.Count > 0) RefazerGrupos();
            }

            var cam = FlightCamera.fetch?.mainCamera;
            foreach (var c in lista)
            {
                if (c.Raiz == null) continue;
                var m = c.Nave.FindVesselModuleImplementing<OPMObras>();
                float f = (float)Math.Max(0, Math.Min(1, c.Obra.Feito / Math.Max(c.Obra.Custo, 1e-9)));
                c.BarraCheia.localScale = new Vector3(Mathf.Max(0.001f, c.Largura * f), 0.14f, 0.02f);
                c.BarraCheia.localPosition = new Vector3(-c.Largura * (1 - f) / 2f, 0, -0.02f);
                var o = c.Obra;
                string linha2;
                if (o.Pausada) linha2 = "PARADA";
                else
                {
                    double falta = o.Falta();
                    linha2 = $"{o.Kerbals} kerbal{(o.Kerbals == 1 ? "" : "s")}" + (double.IsInfinity(falta) ? "" : " • " + KSPUtil.PrintTimeCompact(falta, false));
                    var est = o.Estado.Length > 0 && o.Estado != "esperando kerbal" ? o.Estado : (m != null && o.Kerbals > 0 ? m.Aviso : o.Estado);
                    if (!string.IsNullOrEmpty(est)) linha2 += "\n" + est;
                }
                c.Texto.text = $"{PartLoader.getPartInfoByName(o.Peca)?.title}\n{f * 100:F0}% • prioridade {Obra.NomesPrioridade[Mathf.Clamp(o.Prioridade, 0, 2)]}\n{linha2}";
                if (cam != null)
                {
                    var placa = c.Texto.transform.parent;
                    placa.rotation = Quaternion.LookRotation(placa.position - cam.transform.position, cam.transform.up);
                }
            }

            // kerbals de cada grupo: os que sobram num grupo vão andando para o grupo que precisa (mesma nave)
            foreach (var porNave in grupos.Where(g => g.Bonecos != null).GroupBy(g => g.Nave))
            {
                var m = porNave.Key?.FindVesselModuleImplementing<OPMObras>();
                bool trabalhando = m != null && (string.IsNullOrEmpty(m.Aviso) || m.Aviso.StartsWith("sem RocketParts") || m.Aviso.StartsWith("sem componentes"));
                var quer = new Dictionary<Grupo, int>();
                foreach (var g in porNave)
                {
                    int q = trabalhando ? g.M.Where(c => !c.Obra.Pausada && !c.Obra.Estado.StartsWith("sem RocketParts") && !c.Obra.Estado.StartsWith("sem componentes")).Sum(c => c.Obra.Kerbals) : 0;
                    bool perto = cam != null && (cam.transform.position - g.Raiz.transform.position).sqrMagnitude < 400f * 400f;
                    if (!perto || TimeWarp.CurrentRate > 10f || !ConfigConstrucao.Bonecos) q = 0;
                    quer[g] = q;
                }
                var sobra = new List<Bonecos.Boneco>();
                foreach (var g in porNave) while (g.Bonecos.Quantidade > quer[g]) sobra.Add(g.Bonecos.Tirar());
                foreach (var g in porNave.OrderBy(x => x.Pg.Centro.sqrMagnitude))
                    while (g.Bonecos.Quantidade < quer[g] && sobra.Count > 0)
                    {   // o mais perto vai
                        var b = sobra.OrderBy(x => x.G == null ? float.MaxValue : (x.G.transform.position - g.Pg.Centro).sqrMagnitude).First();
                        sobra.Remove(b); g.Bonecos.Receber(b);
                    }
                foreach (var b in sobra) Bonecos.Apagar(b);
                foreach (var g in porNave) g.Bonecos.Atualizar(quer[g], cam);
            }

            // clique no canteiro abre o menu dele
            if (Input.GetMouseButtonDown(0) && !ModoPosicionar.Ativo && GUIUtility.hotControl == 0 && cam != null && lista.Count > 0)
            {
                var raio = cam.ScreenPointToRay(Input.mousePosition);
                if (Physics.Raycast(raio, out var hit, 2000f, 1 << 2, QueryTriggerInteraction.Collide))
                {
                    var cl = lista.FirstOrDefault(x => x.Clique == hit.collider);
                    if (cl != null) { aberto = cl; janela.x = Mathf.Min(Input.mousePosition.x + 20, Screen.width - janela.width); janela.y = Mathf.Clamp(Screen.height - Input.mousePosition.y, 0, Screen.height - janela.height); }
                }
            }

            // para de acelerar quando a obra acelerada termina (ou sai da fila)
            if (acelerando != null && TimeWarp.CurrentRateIndex > 0)
            {
                bool naFila = FlightGlobals.VesselsLoaded.Any(v => v.FindVesselModuleImplementing<OPMObras>()?.Fila.Contains(acelerando) == true);
                if (!naFila || acelerando.Pronta) { TimeWarp.SetRate(0, true); acelerando = null; ScreenMessages.PostScreenMessage("Obra concluída: tempo normal.", 4f); }
            }
            else if (acelerando != null && TimeWarp.CurrentRateIndex == 0) acelerando = null;
        }

        /// <summary>Acelera o tempo (o que o jogo permitir) até a obra terminar.</summary>
        public static void Acelerar(Vessel v, Obra o)
        {
            if (inst == null || TimeWarp.fetch == null || o == null) return;
            var m = v.FindVesselModuleImplementing<OPMObras>();
            if (m == null) return;
            m.Alocar();
            double falta = o.Falta();
            if (double.IsInfinity(falta)) { ScreenMessages.PostScreenMessage("Ninguém está trabalhando nessa obra.", 3f); return; }
            if (OPMObras.ComTAC && !m.Turnos) falta *= 2;   // diurno/noturno: metade do dia
            TimeWarp.fetch.Mode = TimeWarp.Modes.HIGH;
            int idx = 1;
            for (int i = 1; i < TimeWarp.fetch.warpRates.Length; i++) if (TimeWarp.fetch.warpRates[i] <= Math.Max(falta / 20.0, 5)) idx = i;
            TimeWarp.SetRate(idx, false);
            inst.acelerando = o;
            ScreenMessages.PostScreenMessage($"Acelerando a obra ({TimeWarp.fetch.warpRates[idx]}x)", 3f);
        }

        /// <summary>Para o teste da bancada.</summary>
        public static string Diagnostico()
        {
            if (inst == null) return "sem canteiros";
            return string.Join(" | ", inst.grupos.Select(g => $"grupo[{string.Join("+", g.M.Select(c => c.Obra.Peca))}] {g.Pg.A1 * 2:F1}x{g.Pg.A2 * 2:F1} m, kerbals {g.Bonecos?.Quantidade ?? 0}"));
        }

        void OnGUI()
        {
            if (aberto == null) return;
            GUI.skin = HighLogic.Skin;
            janela = GUILayout.Window(GetInstanceID(), janela, id =>
            {
                var c = aberto; if (c == null) return;
                var m = c.Nave.FindVesselModuleImplementing<OPMObras>();
                var o = c.Obra;
                var av = PartLoader.getPartInfoByName(o.Peca);
                GUILayout.Label($"<b>{av?.title}</b>");
                GUILayout.Label($"{100 * o.Feito / Math.Max(o.Custo, 1e-9):F0}% de {o.TextoCusto()}" + (o.Pausada ? " • PARADA" : ""));
                if (m != null)
                {
                    double falta = o.Falta();
                    GUILayout.Label($"Kerbals nesta obra: {o.Kerbals} de {OPMObras.Limite(o)} que cabem" + (o.Manual >= 0 ? " (escolhido à mão)" : " (automático)")
                        + $"\nLivres na base: {m.Livres} • ritmo {o.RitmoAtual:F2} t/h" + (double.IsInfinity(falta) ? "" : " • falta " + KSPUtil.PrintTimeCompact(falta, false))
                        + $"\nModo {m.Modo()}" + (string.IsNullOrEmpty(o.Estado) ? "" : " • " + o.Estado));
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("Prioridade:", GUILayout.Width(80));
                    for (int p = 0; p < 3; p++)
                        if (GUILayout.Toggle(o.Prioridade == p, Obra.NomesPrioridade[p], "Button") && o.Prioridade != p) { o.Prioridade = p; m.Alocar(); }
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("Pedir kerbal")) { var e = m.PedirKerbal(o, +1); if (e != null) ScreenMessages.PostScreenMessage(e, 3f); }
                    if (GUILayout.Button("Retirar kerbal")) m.PedirKerbal(o, -1);
                    if (o.Manual >= 0 && GUILayout.Button("Automático")) { o.Manual = -1; m.Alocar(); }
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button(o.Pausada ? "Retomar obra" : "Parar obra")) { o.Pausada = !o.Pausada; m.Alocar(); }
                    if (!o.Pausada && GUILayout.Button("Acelerar")) Acelerar(c.Nave, o);
                    if (TimeWarp.CurrentRateIndex > 0 && GUILayout.Button("Tempo normal")) { TimeWarp.SetRate(0, true); acelerando = null; }
                    GUILayout.EndHorizontal();
                }
                if (GUILayout.Button("Fechar")) aberto = null;
                GUI.DragWindow();
            }, "Obra");
        }
    }

    /// <summary>Kerbals de enfeite em volta da obra: andam, carregam caixas e trabalham. Sem física, sem save.</summary>
    public class Bonecos
    {
        public class Boneco
        {
            public GameObject G; public Animation Anim; public Transform Mao; public GameObject Carga;
            public Vector3 Destino; public float Espera; public bool Carregando; public int Setor; public float AlturaPe; public AudioSource Som; public float ProximoSom;
            public bool Mudando;   // indo a pé para outra obra
        }

        /// <summary>Tira um kerbal deste grupo (ele continua no mundo até outro grupo receber).</summary>
        public Boneco Tirar()
        {
            var b = lista[lista.Count - 1]; lista.RemoveAt(lista.Count - 1);
            Carga(b, false);
            return b;
        }

        /// <summary>Solta todos (o grupo vai ser refeito).</summary>
        public List<Boneco> Soltar()
        {
            var r = new List<Boneco>(lista);
            foreach (var b in r) Carga(b, false);
            lista.Clear();
            return r;
        }

        /// <summary>Recebe um kerbal que vem andando de outra obra.</summary>
        public void Receber(Boneco b)
        {
            if (b?.G == null) return;
            b.G.transform.SetParent(raiz, true);
            b.Setor = lista.Count; b.Carregando = false; b.Espera = 0; b.Mudando = true;
            b.Destino = PontoNoSetor(b.Setor, lista.Count + 1);
            lista.Add(b);
        }

        public static void Apagar(Boneco b) { if (b?.G != null) UnityEngine.Object.Destroy(b.G); }

        static GameObject modelo; static bool procurado;
        static string clipAndar, clipParado, clipTrabalho;
        readonly Transform raiz; readonly Vector3 centro, ext; readonly Vessel nave;
        readonly List<Boneco> lista = new List<Boneco>();
        readonly System.Random sorte = new System.Random();

        public int Quantidade { get { return lista.Count; } }

        readonly Pegada pg; readonly List<Vector3> itensL;
        public Bonecos(Transform raiz, Pegada pg, List<Vector3> itensLocais, Vessel nave)
        { this.raiz = raiz; this.pg = pg; this.itensL = itensLocais ?? new List<Vector3>(); this.nave = nave; this.centro = pg.CentroL; this.ext = new Vector3(pg.A1, 0, pg.A2); }

        static void Procurar()
        {
            if (procurado) return;
            procurado = true;
            var av = PartLoader.getPartInfoByName("kerbalEVA");
            var anim = av?.partPrefab?.GetComponentInChildren<Animation>(true);
            if (anim == null) { Debug.Log("[OPM Construção] modelo de kerbal não encontrado: sem bonecos"); return; }
            modelo = av.partPrefab.gameObject;   // o prefab inteiro: o esqueleto do corpo fica fora do objeto da animação
            var nomes = new List<string>(); foreach (AnimationState s in anim) nomes.Add(s.name);
            clipAndar = nomes.FirstOrDefault(n => n.Contains("wkC_forward")) ?? nomes.FirstOrDefault(n => n.ToLower().Contains("walk"));
            clipParado = nomes.FirstOrDefault(n => n.ToLower() == "idle") ?? nomes.FirstOrDefault(n => n.ToLower().Contains("idle"));
            clipTrabalho = nomes.FirstOrDefault(n => n.ToLower().Contains("repair")) ?? nomes.FirstOrDefault(n => n.ToLower().Contains("wrench"))
                ?? nomes.FirstOrDefault(n => n.ToLower().Contains("flag")) ?? nomes.FirstOrDefault(n => n.ToLower().Contains("idle_b")) ?? clipParado;
            Debug.Log($"[OPM Construção] bonecos: modelo={modelo.name} andar={clipAndar} parado={clipParado} trabalho={clipTrabalho}; clipes: {string.Join(", ", nomes)}");
        }

        // pontos no plano do chão (perpendicular ao "cima" do planeta), em volta do centro da obra
        Vector3 Cima() { return (raiz.TransformPoint(centro) - nave.mainBody.position).normalized; }
        /// <summary>Ponto junto ao andaime (pelo lado de fora, ~40 cm), no trecho do perímetro deste kerbal.</summary>
        Vector3 PontoNoSetor(int i, int n)
        {
            float perim = 4 * (pg.A1 + pg.A2);
            float largura = perim / Math.Max(n, 1);
            float s0 = i * largura + largura * (float)(0.15 + 0.7 * sorte.NextDouble());
            float a1 = pg.A1 + 0.4f, a2 = pg.A2 + 0.4f;
            // anda pelo retângulo: lado de baixo, direita, cima, esquerda
            float l1 = 2 * pg.A1, l2 = 2 * pg.A2; s0 %= perim;
            float u, w;
            if (s0 < l1) { u = -pg.A1 + s0; w = -a2; }
            else if (s0 < l1 + l2) { u = a1; w = -pg.A2 + (s0 - l1); }
            else if (s0 < 2 * l1 + l2) { u = pg.A1 - (s0 - l1 - l2); w = a2; }
            else { u = -a1; w = pg.A2 - (s0 - 2 * l1 - l2); }
            return pg.Ponto(u, w);
        }

        /// <summary>Um item (ferramenta/caixa) para buscar; sem itens, outro ponto do próprio trecho.</summary>
        Vector3 Ferramenta(int i, int n)
        {
            if (itensL.Count == 0) return PontoNoSetor(i, n);
            return raiz.TransformPoint(itensL[sorte.Next(itensL.Count)]);
        }

        Vector3 PontoMaisPerto(Vector3 p)
        {
            var d = p - pg.Centro; float u = Vector3.Dot(d, pg.E1), w = Vector3.Dot(d, pg.E2);
            float a1 = pg.A1 + 0.4f, a2 = pg.A2 + 0.4f;
            if (Mathf.Abs(u) / a1 > Mathf.Abs(w) / a2) u = Mathf.Sign(u) * a1; else w = Mathf.Sign(w) * a2;
            return pg.Ponto(Mathf.Clamp(u, -a1, a1), Mathf.Clamp(w, -a2, a2));
        }

        void Chao(Boneco b)
        {
            var cima = Cima();
            if (Physics.Raycast(b.G.transform.position + cima * 30f, -cima, out var hit, 80f, 1 << 15, QueryTriggerInteraction.Ignore))
                b.G.transform.position = hit.point + cima * b.AlturaPe;
        }

        public void Atualizar(int quantos, Camera cam)
        {
            Procurar();
            if (modelo == null || raiz == null) return;
            bool perto = cam != null && (cam.transform.position - raiz.position).sqrMagnitude < 400f * 400f;
            if (!perto || TimeWarp.CurrentRate > 10f) quantos = 0;
            while (lista.Count > quantos) { var b = lista[lista.Count - 1]; UnityEngine.Object.Destroy(b.G); lista.RemoveAt(lista.Count - 1); }
            while (lista.Count < quantos)
            {
                var g = Visual.CopiaVisual(modelo, true);
                g.transform.SetParent(raiz, true);
                g.transform.localScale = Vector3.one;
                var b = new Boneco { G = g, Anim = g.GetComponentInChildren<Animation>(), Setor = lista.Count };
                { var rot0 = g.transform.rotation; g.transform.rotation = Quaternion.identity; var lb0 = Visual.Limites(g); g.transform.rotation = rot0; b.AlturaPe = Mathf.Max(0f, -lb0.min.y); }
                b.Som = g.AddComponent<AudioSource>(); b.Som.playOnAwake = false; b.Som.spatialBlend = 1f; b.Som.rolloffMode = AudioRolloffMode.Linear;
                b.Som.minDistance = 3f; b.Som.maxDistance = 60f; b.ProximoSom = 1f + (float)sorte.NextDouble() * 3f;
                b.Mao = g.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.ToLower().Contains("hand") && (t.name.ToLower().Contains("r_") || t.name.ToLower().Contains("right")));
                g.transform.position = PontoNoSetor(b.Setor, quantos);
                b.Destino = PontoNoSetor(b.Setor, quantos);
                b.Espera = (float)sorte.NextDouble() * 3f;
                Chao(b);
                lista.Add(b);
            }
            float dt = Time.deltaTime;
            var cima = Cima();
            var centroMundo = raiz.TransformPoint(centro);
            foreach (var b in lista)
            {
                if (b.G == null) continue;
                if (b.Espera > 0)
                {
                    b.Espera -= dt;
                    Tocar(b, b.Carregando ? clipParado : clipTrabalho);
                    if (!b.Carregando) Barulho(b, dt);
                    if (b.Espera <= 0) b.Destino = !b.Carregando && sorte.NextDouble() < 0.5 ? Ferramenta(b.Setor, lista.Count) : PontoNoSetor(b.Setor, lista.Count);
                    continue;
                }
                var pos = b.G.transform.position;
                var d = Vector3.ProjectOnPlane(b.Destino - pos, cima);
                if (d.magnitude < 0.2f)
                {
                    b.Mudando = false;
                    // chegou: se foi buscar ferramenta, pega e volta; se está no andaime, trabalha virado para a obra
                    bool noAndaime = !b.Carregando && (b.Destino - PontoMaisPerto(pos)).sqrMagnitude < 0.5f;
                    if (!b.Carregando && !noAndaime) { b.Carregando = true; Carga(b, true); b.Espera = 0.8f; b.Destino = PontoNoSetor(b.Setor, lista.Count); continue; }
                    if (b.Carregando) { b.Carregando = false; Carga(b, false); }
                    b.Espera = 2.5f + (float)sorte.NextDouble() * 4f;
                    var olhar = Vector3.ProjectOnPlane(centroMundo - pos, cima);
                    if (olhar.sqrMagnitude > 1e-4f) b.G.transform.rotation = Quaternion.LookRotation(olhar.normalized, cima);
                    continue;
                }
                b.G.transform.position = pos + d.normalized * Mathf.Min(d.magnitude, (b.Mudando ? 1.8f : 1.1f) * dt);
                b.G.transform.rotation = Quaternion.Slerp(b.G.transform.rotation, Quaternion.LookRotation(d.normalized, cima), 8f * dt);
                Tocar(b, clipAndar);
                Chao(b);
            }
        }

        // sons de obra (KIS: parafusadeira/chave; jogo base: reparo; KAS: montagem de treliça)
        static readonly string[] SonsObra = { "KIS/Sounds/attachScrewdriver", "KIS/Sounds/attachWrench", "KIS/Sounds/detachScrewdriver", "Squad/Sounds/repairKit_repair1", "Squad/Sounds/repairKit_repair2", "KAS/Sounds/strutBuild", "KIS/Sounds/attachPart" };
        static List<AudioClip> clipes;
        public static AudioClip Clip(string caminho) { try { return GameDatabase.Instance.GetAudioClip(caminho); } catch { return null; } }

        void Barulho(Boneco b, float dt)
        {
            if (b.Som == null || TimeWarp.CurrentRate > 4f || !ConfigConstrucao.Sons) return;
            b.ProximoSom -= dt;
            if (b.ProximoSom > 0) return;
            b.ProximoSom = 2f + (float)sorte.NextDouble() * 3f;
            if (clipes == null) { clipes = SonsObra.Select(Clip).Where(x => x != null).ToList(); Debug.Log($"[OPM Construção] sons de obra: {clipes.Count} de {SonsObra.Length}"); }
            if (clipes.Count == 0) return;
            b.Som.volume = GameSettings.SHIP_VOLUME * 0.8f;
            b.Som.pitch = 0.9f + (float)sorte.NextDouble() * 0.2f;
            b.Som.PlayOneShot(clipes[sorte.Next(clipes.Count)]);
        }

        void Tocar(Boneco b, string clip)
        {
            if (b.Anim == null || string.IsNullOrEmpty(clip)) return;
            if (!b.Anim.IsPlaying(clip)) { b.Anim[clip].wrapMode = WrapMode.Loop; b.Anim.CrossFade(clip, 0.2f); }
        }

        void Carga(Boneco b, bool levar)
        {
            if (levar && b.Carga == null)
            {
                b.Carga = GameObject.CreatePrimitive(PrimitiveType.Cube); UnityEngine.Object.Destroy(b.Carga.GetComponent<Collider>());
                b.Carga.GetComponent<Renderer>().sharedMaterial = Visual.Caixa();
                b.Carga.transform.SetParent(b.Mao != null ? b.Mao : b.G.transform, false);
                b.Carga.transform.localScale = Vector3.one * 0.28f;
                b.Carga.transform.localPosition = b.Mao != null ? new Vector3(0, 0.1f, 0.12f) : new Vector3(0, 0.9f, 0.35f);
            }
            else if (!levar && b.Carga != null) { UnityEngine.Object.Destroy(b.Carga); b.Carga = null; }
        }

        public void Destruir() { foreach (var b in lista) if (b.G != null) UnityEngine.Object.Destroy(b.G); lista.Clear(); }
    }
}
