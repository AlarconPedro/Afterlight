using System.Collections.Generic;
using UnityEngine;

namespace OPMColonias
{
    /// <summary>
    /// OPM-KSP: objetos com shader que a placa/API não roda. Alguns sistemas trazem efeitos em pacotes de assets
    /// compilados só para Windows/DirectX (jatos do pulsar Anubis, disco planetário de Agaea, via ScaledDecorator); no
    /// OpenGL do Mac o shader ausente aparece rosa ou preto. Aqui, só quando o shader não é suportado, ele vira um brilho
    /// aditivo do próprio KSP com a mesma textura e cor; sem textura, o objeto é escondido. No Windows nada muda.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class ShadersSemSuporte : MonoBehaviour
    {
        static Shader brilho;
        static readonly HashSet<Material> tratados = new HashSet<Material>();

        void Awake()
        {
            DontDestroyOnLoad(this);
            GameEvents.onLevelWasLoadedGUIReady.Add(s => { if (s != GameScenes.LOADING) StartCoroutine(Varrer()); });
        }

        System.Collections.IEnumerator Varrer()
        {
            yield return new WaitForSecondsRealtime(2);   // ScaledDecorator e afins instanciam no início da cena
            if (brilho == null) brilho = Shader.Find("KSP/Particles/Additive") ?? Shader.Find("Legacy Shaders/Particles/Additive");
            if (brilho != null && !brilho.isSupported) brilho = Shader.Find("Legacy Shaders/Particles/Additive");
            int trocados = 0, escondidos = 0, nativos = 0;
            bool openGL = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.OpenGLCore;
            var nomes = new HashSet<string>();
            foreach (var r in Resources.FindObjectsOfTypeAll<Renderer>())
            {
                if (r == null || !r.gameObject.scene.IsValid()) continue;   // só objetos da cena (não prefabs)
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null || tratados.Contains(m)) continue;
                    // Pacotes de mods podem trazer CÓPIAS de shaders padrão do Unity (Standard, Particles/...) compiladas só
                    // para DirectX: no OpenGL ficam sem passes (preto/rosa) mesmo quando o jogo tem o original. Troca pela
                    // versão do próprio jogo — o mesmo shader, compilado para esta placa.
                    // shaders do próprio Unity (Standard, Particles/..., Legacy Shaders/...): a cópia do pacote costuma vir sem os
                    // passes de OpenGL; os do KSP e de mods só são trocados se estiverem quebrados
                    var sn = m.shader.name;
                    bool doUnity = sn == "Standard" || sn.StartsWith("Particles/") || sn.StartsWith("Legacy Shaders/") || sn.StartsWith("Unlit/");
                    if (openGL && (doUnity || !m.shader.isSupported || m.shader.passCount == 0))
                    {
                        var nativo = Shader.Find(m.shader.name);
                        if (nativo != null && nativo != m.shader && nativo.isSupported)
                        {
                            nomes.Add(m.shader.name + " (cópia do pacote)");
                            m.shader = nativo; tratados.Add(m); nativos++; continue;
                        }
                    }
                    if (m.shader.isSupported) continue;
                    nomes.Add(m.shader.name);
                    var tex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                    // partículas (feixes, jatos) podem não ter textura: o brilho usa a cor das próprias partículas
                    if (brilho == null || (tex == null && !(r is ParticleSystemRenderer))) { r.enabled = false; escondidos++; continue; }
                    var cor = m.HasProperty("_TintColor") ? m.GetColor("_TintColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
                    m.shader = brilho;
                    if (tex != null) m.SetTexture("_MainTex", tex);
                    if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", cor * 0.5f);
                    tratados.Add(m); trocados++;
                }
            }
            if (trocados + escondidos + nativos > 0)
                Debug.Log($"[OPM Shaders] {string.Join(", ", nomes)} — {nativos} voltaram ao shader do jogo, {trocados} viraram brilho, {escondidos} objetos escondidos");
        }
    }
}
