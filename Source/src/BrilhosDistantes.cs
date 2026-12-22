using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace OPMColonias
{
    /// <summary>
    /// OPM-KSP: o Scatterer desenha o brilho (sunflare) de TODAS as estrelas a cada quadro — um quadro de tela
    /// inteira com shader pesado, raycasts e textura de extinção por estrela —, mesmo de estrelas a anos-luz.
    /// Com os 6 brilhos extras do Kcalbeloh isso custava ~18 ms por quadro no Mac.
    /// Aqui, duas vezes por segundo, os brilhos de estrelas distantes são retirados da lista do Scatterer
    /// (nada deles é processado) e voltam quando você se aproxima. Fica ligado o brilho da estrela mais próxima
    /// e de qualquer estrela a até `fator` vezes essa distância. Tudo por reflexão: sem alterar o Scatterer.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class BrilhosDistantes : MonoBehaviour
    {
        bool ativo = true;
        double fator = 50;

        // Reflexão no Scatterer
        Type tScatterer;
        PropertyInfo pInstance; FieldInfo fInstance;
        FieldInfo fManager, fDict;
        FieldInfo fSource, fGameObject, fHookNear, fHookScaled;

        object managerAtual;                                   // SunflareManager da cena atual
        readonly Dictionary<string, Component> retirados = new Dictionary<string, Component>();

        void Awake()
        {
            DontDestroyOnLoad(this);
            GameEvents.onGameSceneLoadRequested.Add(AntesDeTrocarCena);
        }

        void OnDestroy() => GameEvents.onGameSceneLoadRequested.Remove(AntesDeTrocarCena);

        IEnumerator Start()
        {
            var cfg = GameDatabase.Instance?.GetConfigNodes("OPM_SCATTERER").FirstOrDefault();
            if (cfg != null)
            {
                bool.TryParse(cfg.GetValue("cortarBrilhosDistantes") ?? "true", out ativo);
                double.TryParse(cfg.GetValue("fatorDistancia"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f);
                if (f > 1) fator = f;
            }
            if (!ativo || !Resolver()) yield break;
            Debug.Log($"[OPM-KSP] Brilhos de estrelas distantes: ligado (fator {fator}).");

            var espera = new WaitForSecondsRealtime(0.5f);
            while (true)
            {
                try { Atualizar(); }
                catch (Exception e) { Debug.LogWarning("[OPM-KSP] Brilhos distantes: " + e.Message); }
                yield return espera;
            }
        }

        bool Resolver()
        {
            tScatterer = AssemblyLoader.loadedAssemblies
                .Where(a => a.name.Equals("scatterer", StringComparison.OrdinalIgnoreCase) || a.name.Equals("Scatterer", StringComparison.OrdinalIgnoreCase))
                .SelectMany(a => { try { return a.assembly.GetTypes(); } catch { return new Type[0]; } })
                .FirstOrDefault(t => t.FullName == "Scatterer.Scatterer");
            if (tScatterer == null) return false;

            const BindingFlags T = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            pInstance = tScatterer.GetProperty("Instance", T);
            fInstance = tScatterer.GetField("Instance", T) ?? tScatterer.GetField("instance", T);
            fManager = tScatterer.GetField("sunflareManager", T);
            var tFlare = tScatterer.Assembly.GetType("Scatterer.SunFlare");
            var tManager = tScatterer.Assembly.GetType("Scatterer.SunflareManager");
            fDict = tManager?.GetField("scattererSunFlares", T);
            fSource = tFlare?.GetField("source", T);
            fGameObject = tFlare?.GetField("sunflareGameObject", T);
            fHookNear = tFlare?.GetField("nearCameraHook", T);
            fHookScaled = tFlare?.GetField("scaledCameraHook", T);
            var ok = (pInstance != null || fInstance != null) && fManager != null && fDict != null && fSource != null;
            if (!ok) Debug.Log("[OPM-KSP] Brilhos distantes: versão do Scatterer diferente da esperada; desligado.");
            return ok;
        }

        IDictionary Dicionario(out object manager)
        {
            manager = null;
            var inst = pInstance != null ? pInstance.GetValue(null, null) : fInstance.GetValue(null);
            if (inst == null) return null;
            manager = fManager.GetValue(inst);
            if (manager == null || (manager is UnityEngine.Object uo && uo == null)) return null;
            return fDict.GetValue(manager) as IDictionary;
        }

        void Atualizar()
        {
            var dict = Dicionario(out var manager);
            if (dict == null) { retirados.Clear(); managerAtual = null; return; }
            if (!ReferenceEquals(manager, managerAtual)) { retirados.Clear(); managerAtual = manager; } // cena nova: Scatterer recriou tudo
            if (ScaledCamera.Instance == null || ScaledCamera.Instance.cam == null) return;

            Vector3d camera = ScaledSpace.ScaledToLocalSpace(ScaledCamera.Instance.cam.transform.position);

            // Todos os brilhos (na lista do Scatterer + os que retiramos) com a distância até a estrela
            var todos = new List<(string nome, Component flare, double dist)>();
            foreach (DictionaryEntry e in dict) todos.Add(((string)e.Key, (Component)e.Value, Distancia((Component)e.Value, camera)));
            foreach (var kv in retirados) todos.Add((kv.Key, kv.Value, Distancia(kv.Value, camera)));
            if (todos.Count == 0) return;

            double maisProxima = todos.Min(t => t.dist);
            double limite = Math.Max(maisProxima * fator, 1e9);

            foreach (var (nome, flare, dist) in todos)
            {
                if (flare == null) continue;
                bool deveFicar = dist <= limite;
                bool estaNaLista = dict.Contains(nome);
                if (!deveFicar && estaNaLista) { dict.Remove(nome); retirados[nome] = flare; Ligar(flare, false); }
                else if (deveFicar && !estaNaLista) { retirados.Remove(nome); dict[nome] = flare; Ligar(flare, true); }
            }
        }

        double Distancia(Component flare, Vector3d camera)
        {
            var corpo = fSource.GetValue(flare) as CelestialBody;
            return corpo == null ? double.MaxValue : (corpo.position - camera).magnitude;
        }

        void Ligar(Component flare, bool ligado)
        {
            if (flare is Behaviour b) b.enabled = ligado;
            (fGameObject?.GetValue(flare) as GameObject)?.SetActive(ligado);
            if (!ligado)
            {
                if (fHookNear?.GetValue(flare) is Behaviour hn && hn) hn.enabled = false;
                if (fHookScaled?.GetValue(flare) is Behaviour hs && hs) hs.enabled = false;
            }
            // ao religar, o próprio Update do Scatterer escolhe qual gancho de câmera ativar
        }

        /// <summary>Antes de trocar de cena, devolve tudo ao Scatterer para ele destruir os brilhos corretamente.</summary>
        void AntesDeTrocarCena(GameScenes cena)
        {
            try
            {
                var dict = Dicionario(out _);
                if (dict != null)
                    foreach (var kv in retirados) { if (kv.Value != null) { dict[kv.Key] = kv.Value; Ligar(kv.Value, true); } }
            }
            catch (Exception e) { Debug.LogWarning("[OPM-KSP] Brilhos distantes (troca de cena): " + e.Message); }
            retirados.Clear();
            managerAtual = null;
        }
    }
}
