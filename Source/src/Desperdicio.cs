using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KSP.UI;
using KSP.UI.Screens.Flight;
using UnityEngine;

namespace OPMColonias
{
    /// <summary>
    /// OPM-KSP: corta desenho que ninguém vê (mesma ideia do Culling, para as telas e retratos).
    /// 1) Telas do MAS: cada monitor tem uma câmera que desenha a tela a cada quadro, mesmo com o jogador fora da
    ///    nave (o próprio MAS liga e deixa ligada). Aqui ela só desenha no IVA e com o interior daquela peça à vista;
    ///    fora disso a tela fica com a última imagem (pela janela do Real Windows continua aparecendo).
    /// 2) Retratos dos kerbals: cada tripulante da nave ativa tem uma câmera desenhando o retrato a cada quadro, mas a
    ///    barra mostra poucos de cada vez. Só desenham os retratos que estão na tela.
    /// Configurável em OPMColonias.cfg (nó OPM_DESPERDICIO: telasMAS, retratos).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class Desperdicio : MonoBehaviour
    {
        static bool telasMAS = true, retratos = true;
        static Type tipoMonitor; static FieldInfo fCamera; static bool procurou;

        readonly List<KeyValuePair<InternalModule, Camera>> telas = new List<KeyValuePair<InternalModule, Camera>>();
        readonly HashSet<Camera> retratosDesligados = new HashSet<Camera>();
        float proximaLista, proximaTela;
        int telasDesligadas;

        void Start()
        {
            foreach (var no in GameDatabase.Instance.GetConfigNodes("OPM_DESPERDICIO"))
            {
                bool b;
                if (bool.TryParse(no.GetValue("telasMAS"), out b)) telasMAS = b;
                if (bool.TryParse(no.GetValue("retratos"), out b)) retratos = b;
            }
            if (!procurou)
            {
                procurou = true;
                tipoMonitor = AssemblyLoader.loadedAssemblies.SelectMany(a => { try { return a.assembly.GetTypes(); } catch { return new Type[0]; } })
                    .FirstOrDefault(x => x.FullName == "AvionicsSystems.MASMonitor");
                fCamera = tipoMonitor?.GetField("screenCamera", BindingFlags.Instance | BindingFlags.NonPublic);
                Debug.Log($"[OPM Desperdício] telas MAS: {(fCamera != null ? "ok" : "MAS não encontrado")}; retratos: {retratos}");
            }
        }

        void LateUpdate()
        {
            if (retratos) Retratos();
            if (telasMAS && fCamera != null) Telas();
        }

        // ---------- telas do MAS ----------
        void Telas()
        {
            var agora = Time.unscaledTime;
            if (agora >= proximaLista)
            {
                proximaLista = agora + 2f;
                telas.Clear();
                foreach (var v in FlightGlobals.VesselsLoaded)
                    foreach (var p in v.parts)
                    {
                        if (p.internalModel == null) continue;
                        foreach (var prop in p.internalModel.props)
                            foreach (var m in prop.internalModules)
                                if (m != null && m.GetType() == tipoMonitor && fCamera.GetValue(m) is Camera c && c != null)
                                    telas.Add(new KeyValuePair<InternalModule, Camera>(m, c));
                    }
            }
            if (agora < proximaTela) return;
            proximaTela = agora + 0.25f;

            var modo = CameraManager.Instance != null ? CameraManager.Instance.currentCameraMode : CameraManager.CameraMode.Flight;
            bool noIva = modo == CameraManager.CameraMode.IVA || modo == CameraManager.CameraMode.Internal;
            int desligadas = 0;
            foreach (var kv in telas)
            {
                var m = kv.Key; var c = kv.Value;
                if (m == null || c == null) continue;
                bool ver = noIva && m.internalProp != null && m.internalProp.gameObject.activeInHierarchy && AlgumVisivel(m.internalProp);
                if (c.enabled != ver) c.enabled = ver;
                if (!ver) desligadas++;
            }
            if (desligadas != telasDesligadas) { telasDesligadas = desligadas; Debug.Log($"[OPM Desperdício] telas MAS desenhando: {telas.Count - desligadas} de {telas.Count}"); }
        }

        // o interior pode estar ativo mas escondido pelo Culling (escotilha fechada): vale se algum pedaço do prop foi desenhado
        static bool AlgumVisivel(InternalProp prop)
        {
            foreach (var r in prop.GetComponentsInChildren<Renderer>())
                if (r.enabled && r.isVisible) return true;
            return false;
        }

        // ---------- retratos ----------
        void Retratos()
        {
            var galeria = KerbalPortraitGallery.Instance;
            var visiveis = new HashSet<Kerbal>();
            bool uiVisivel = galeria != null && galeria.gameObject.activeInHierarchy && UIMasterController.Instance != null && UIMasterController.Instance.mainCanvas.enabled;
            if (uiVisivel)
                foreach (var pr in galeria.Portraits)
                    if (pr != null && pr.crewMember != null && pr.gameObject.activeInHierarchy && NaTela(pr.transform as RectTransform))
                        visiveis.Add(pr.crewMember);

            foreach (var k in FlightGlobals.ActiveVessel != null ? FlightGlobals.ActiveVessel.GetVesselCrew().Select(c => c.KerbalRef) : Enumerable.Empty<Kerbal>())
            {
                if (k == null || k.kerbalCam == null) continue;
                if (visiveis.Contains(k))
                {
                    if (retratosDesligados.Remove(k.kerbalCam)) k.kerbalCam.enabled = true;
                }
                else if (k.kerbalCam.enabled) { k.kerbalCam.enabled = false; retratosDesligados.Add(k.kerbalCam); }
            }
        }

        static readonly Vector3[] cantos = new Vector3[4];
        static bool NaTela(RectTransform rt)
        {
            if (rt == null) return true;
            rt.GetWorldCorners(cantos);
            var cam = UIMasterController.Instance?.uiCamera;
            Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, cantos[0]), b = RectTransformUtility.WorldToScreenPoint(cam, cantos[2]);
            return b.x > 0 && a.x < Screen.width && b.y > 0 && a.y < Screen.height;
        }

        void OnDestroy()
        {
            foreach (var c in retratosDesligados) if (c != null) c.enabled = true;
            foreach (var kv in telas) if (kv.Value != null) kv.Value.enabled = true;
        }
    }
}
