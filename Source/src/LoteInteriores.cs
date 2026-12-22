using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace OPMColonias
{
    /// <summary>
    /// OPM-KSP: agrupamento (static batching) dos interiores, a mesma ideia do Sodium de juntar blocos numa malha só.
    /// Cada parafuso, painel e prop de um IVA é uma chamada separada à GPU (~1.400 por módulo). Ao entrar no IVA,
    /// a geometria PARADA de cada interior é fundida por material em poucos blocos grandes (StaticBatchingUtility).
    /// Fica de fora tudo que pode se mexer ou mudar: qualquer coisa sob uma animação, props com módulos (MAS, RPM,
    /// escotilhas do FreeIva, assentos), kerbals, objetos com script e malhas que não ficam legíveis na memória.
    /// Feito uma vez por interior (depois que o FreeIva já recortou as escotilhas). Nó OPM_CULLING: agruparInteriores.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class LoteInteriores : MonoBehaviour
    {
        readonly HashSet<int> feitos = new HashSet<int>();
        float proxima;
        public static int Agrupados, Ignorados;
        public static readonly Dictionary<string, int> Motivos = new Dictionary<string, int>();

        void LateUpdate()
        {
            if (!Culling.AgruparInteriores || !Culling.EmIva() || Time.unscaledTime < proxima) return;
            proxima = Time.unscaledTime + 1f;
            var v = FlightGlobals.ActiveVessel;
            if (v == null) return;
            foreach (var p in v.parts)
            {
                var im = p.internalModel;
                if (im == null || !feitos.Add(im.GetInstanceID())) continue;
                try { Agrupar(im); }
                catch (Exception e) { Debug.LogWarning("[OPM Lote] " + p.partInfo.name + ": " + e.Message); }
            }
        }

        static void Agrupar(InternalModel im)
        {
            var raiz = im.transform;
            // o que as regras de escotilha/portal esconderam agora também conta: religa, agrupa e esconde de novo
            var religados = im.GetComponentsInChildren<MeshRenderer>(false).Where(r => !r.enabled && Culling.EscondidosAgora.Contains(r)).ToList();
            foreach (var r in religados) r.enabled = true;
            var animados = TransformsAnimados(im);
            var ok = new List<GameObject>();
            int fora = 0;
            foreach (var mr in im.GetComponentsInChildren<MeshRenderer>(false))
            {
                string motivo = Motivo(mr, raiz, animados);
                if (motivo == null) ok.Add(mr.gameObject);
                else { fora++; int n; Motivos.TryGetValue(motivo, out n); Motivos[motivo] = n + 1; }
            }
            if (ok.Count > 1) StaticBatchingUtility.Combine(ok.ToArray(), im.gameObject);
            foreach (var r in religados) r.enabled = false;
            Agrupados += ok.Count; Ignorados += fora;
            Debug.Log($"[OPM Lote] {im.internalName}: {ok.Count} objetos agrupados, {fora} mantidos separados");
        }

        /// <summary>Toca cada animação do interior em vários pontos e devolve só os objetos que realmente se mexem
        /// (posição, rotação ou escala). A pose original é restaurada depois.</summary>
        static HashSet<Transform> TransformsAnimados(InternalModel im)
        {
            var mexem = new HashSet<Transform>();
            foreach (var anim in im.GetComponentsInChildren<Animation>(true))
            {
                var ts = anim.GetComponentsInChildren<Transform>(true);
                var pos = ts.Select(x => x.localPosition).ToArray();
                var rot = ts.Select(x => x.localRotation).ToArray();
                var esc = ts.Select(x => x.localScale).ToArray();
                bool algum = false;
                foreach (AnimationState st in anim)
                {
                    if (st == null || st.clip == null) continue;
                    algum = true;
                    for (int k = 0; k <= 4; k++)
                    {
                        st.clip.SampleAnimation(anim.gameObject, st.clip.length * k / 4f);
                        for (int i = 0; i < ts.Length; i++)
                            if ((ts[i].localPosition - pos[i]).sqrMagnitude > 1e-8f || Quaternion.Angle(ts[i].localRotation, rot[i]) > 0.01f
                                || (ts[i].localScale - esc[i]).sqrMagnitude > 1e-8f)
                                mexem.Add(ts[i]);
                    }
                }
                if (!algum) continue;
                for (int i = 0; i < ts.Length; i++) { ts[i].localPosition = pos[i]; ts[i].localRotation = rot[i]; ts[i].localScale = esc[i]; }
            }
            return mexem;
        }

        // scripts que só detectam clique/colisão: não movem nem trocam malha
        static readonly HashSet<string> ScriptsInofensivos = new HashSet<string> { "ButtonObject", "ClickWatcher", "CollisionTracker" };
        // módulos do MAS: só mexem nos transforms citados na config do prop (ROTATION/TRANSLATION/... transform = X)
        static readonly Dictionary<string, HashSet<string>> transformsMasPorProp = new Dictionary<string, HashSet<string>>();

        static HashSet<string> TransformsDoMas(string propName)
        {
            HashSet<string> r;
            if (transformsMasPorProp.TryGetValue(propName, out r)) return r;
            r = new HashSet<string>();
            foreach (var n in GameDatabase.Instance.GetConfigNodes("PROP"))
            {
                if (n.GetValue("name") != propName) continue;
                Coletar(n, r);
                break;
            }
            transformsMasPorProp[propName] = r;
            return r;
        }

        static void Coletar(ConfigNode n, HashSet<string> r)
        {
            foreach (ConfigNode.Value v in n.values)
                if (v.name.IndexOf("transform", StringComparison.OrdinalIgnoreCase) >= 0)
                    foreach (var s in v.value.Split(',')) if (s.Trim().Length > 0) r.Add(s.Trim());
            foreach (ConfigNode c in n.nodes) Coletar(c, r);
        }

        static bool SoMas(InternalProp prop) => prop.internalModules.All(m => m != null && m.GetType().Name.StartsWith("MAS"));

        /// <summary>null = seguro (com certeza não se mexe nem muda de malha); senão, o motivo de ficar separado.</summary>
        static string Motivo(MeshRenderer mr, Transform raiz, HashSet<Transform> animados)
        {
            if (!mr.enabled) return "desligado";
            if (mr.isPartOfStaticBatch) return "ja agrupado";
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return "sem malha";
            if (!mf.sharedMesh.isReadable) return "malha nao legivel";
            var caminho = new List<Transform>();
            for (var t = mr.transform; t != null; t = t.parent)
            {
                caminho.Add(t);
                if (animados.Contains(t)) return "animado";
                if (t.GetComponent<Animator>() != null) return "animator";
                foreach (var mb in t.GetComponents<MonoBehaviour>())
                {
                    if (mb == null) continue;
                    var prop = mb as InternalProp;
                    if (prop != null)
                    {
                        if (prop.internalModules == null || prop.internalModules.Count == 0) continue;
                        if (!SoMas(prop)) return "prop com modulo " + prop.internalModules[0].GetType().Name;
                        var nomes = TransformsDoMas(prop.propName);
                        if (caminho.Any(x => nomes.Contains(x.name))) return "parte movel do MAS";
                        continue;
                    }
                    if (mb is InternalModel) continue;
                    if (ScriptsInofensivos.Contains(mb.GetType().Name)) continue;
                    return "script " + mb.GetType().Name;   // texto, kerbal, luzes...
                }
                if (t == raiz) break;
            }
            return null;
        }
    }
}
