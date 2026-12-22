using System;
using System.Collections.Generic;
using System.Linq;
using KerbalColonies;
using KerbalColonies.colonyFacilities;
using KerbalColonies.ResourceManagment;
using UnityEngine;

namespace OPMColonias
{
    /// <summary>
    /// Colonos do Kerbal Colonies consomem suporte à vida do TAC (comida, água, oxigênio) a partir do
    /// armazém da colônia e produzem os resíduos (CO2, água usada, resíduos sólidos).
    /// Sem recurso por tempo demais (mesmos limites do TAC), um colono morre por vez.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class Registro : MonoBehaviour
    {
        void Start()
        {
            Config.Carregar();
            if (!Taxas.Carregar())
            {
                Debug.Log("[OPMColonias] TAC Life Support não encontrado: consumo dos colonos desligado.");
                return;
            }
            // Prioridade 4: roda logo antes da atualização de recursos do KC (5).
            colonyClass.ColonyUpdate.Add(new ColonyAction(SuporteVidaColonia.Registrar, 4));
            Debug.Log($"[OPMColonias] Consumo de suporte à vida dos colonos ativo (mortes: {Config.Mortes}).");
        }
    }

    /// <summary>
    /// Opções do TAC no save atual (Configurações de dificuldade → TAC Life Support):
    /// "Enabled" liga/desliga o suporte à vida no save e a opção de morrer ou hibernar.
    /// Lidas por reflexão para não depender da DLL do TAC.
    /// </summary>
    public static class TacSave
    {
        static Type tipo;
        static bool procurado;

        static GameParameters.CustomParameterNode Parametros()
        {
            if (!procurado)
            {
                procurado = true;
                tipo = AssemblyLoader.loadedAssemblies
                    .SelectMany(a => { try { return a.assembly.GetTypes(); } catch { return new Type[0]; } })
                    .FirstOrDefault(t => t.Name == "TAC_SettingsParms");
                if (tipo != null)
                    Debug.Log("[OPMColonias] Opções do TAC: " + string.Join(", ", tipo.GetFields().Select(f => f.Name + ":" + f.FieldType.Name)));
            }
            if (tipo == null || HighLogic.CurrentGame?.Parameters == null) return null;
            return HighLogic.CurrentGame.Parameters.CustomParams(tipo);
        }

        /// <summary>Valor numérico de uma opção do TAC neste save (abas 2 e 3 da dificuldade), se existir.</summary>
        public static double? Numero(string aba, string campo)
        {
            if (HighLogic.CurrentGame?.Parameters == null || tipo == null) return null;
            var t = tipo.Assembly.GetType(tipo.Namespace == null ? aba : tipo.Namespace + "." + aba) ?? tipo.Assembly.GetTypes().FirstOrDefault(x => x.Name == aba);
            if (t == null) return null;
            var p = HighLogic.CurrentGame.Parameters.CustomParams(t);
            var v = p == null ? null : t.GetField(campo)?.GetValue(p);
            return v is double d ? d : v is float f ? f : v is int i ? (double?)i : null;
        }

        /// <summary>Suporte à vida ligado neste save (padrão: sim).</summary>
        public static bool Ativo
        {
            get
            {
                var p = Parametros();
                var f = tipo?.GetField("enabled");
                return p == null || f == null || !(f.GetValue(p) is bool b) || b;
            }
        }

        /// <summary>O jogador escolheu "hibernar" em vez de "morrer" quando falta recurso.</summary>
        public static bool Hibernar
        {
            get
            {
                var p = Parametros();
                if (p == null) return false;
                var v = tipo.GetField("hibernate")?.GetValue(p);
                if (v is bool b) return b;
                if (v is string s) return s.IndexOf("hibern", StringComparison.OrdinalIgnoreCase) >= 0;
                return false;
            }
        }
    }

    public static class Config
    {
        public static bool Mortes = true;
        public static double MultiplicadorConsumo = 1.0;

        public static void Carregar()
        {
            var n = GameDatabase.Instance.GetConfigNodes("OPM_COLONIAS").FirstOrDefault();
            if (n == null) return;
            bool.TryParse(n.GetValue("mortes"), out Mortes);
            double.TryParse(n.GetValue("multiplicadorConsumo"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out MultiplicadorConsumo);
            if (MultiplicadorConsumo <= 0) MultiplicadorConsumo = 1.0;
        }
    }

    /// <summary>Taxas por kerbal por segundo, lidas da configuração do próprio TAC.</summary>
    public static class Taxas
    {
        public static PartResourceDefinition Food, Water, Oxygen, CO2, Waste, WasteWater;
        public static double FoodRate, WaterRate, OxygenRate, CO2Rate, WasteRate, WasteWaterRate;
        public static double MaxSemFood, MaxSemWater, MaxSemOxygen;

        public static bool Carregar()
        {
            var n = GameDatabase.Instance.GetConfigNodes("TACLSGlobalSettings").FirstOrDefault();
            if (n == null) return false;
            var lib = PartResourceLibrary.Instance;
            Food = lib.GetDefinition(n.GetValue("FoodResource") ?? "Food");
            Water = lib.GetDefinition(n.GetValue("WaterResource") ?? "Water");
            Oxygen = lib.GetDefinition(n.GetValue("OxygenResource") ?? "Oxygen");
            CO2 = lib.GetDefinition(n.GetValue("CarbonDioxideResource") ?? "CarbonDioxide");
            Waste = lib.GetDefinition(n.GetValue("WasteResource") ?? "Waste");
            WasteWater = lib.GetDefinition(n.GetValue("WasteWaterResource") ?? "WasteWater");
            if (Food == null || Water == null || Oxygen == null) return false;
            FoodRate = D(n, "FoodConsumptionRate", 1.6927083333E-05);
            WaterRate = D(n, "WaterConsumptionRate", 1.1188078704E-05);
            OxygenRate = D(n, "OxygenConsumptionRate", 0.001713537562385);
            CO2Rate = D(n, "CO2ProductionRate", 0.00148012889876);
            WasteRate = D(n, "WasteProductionRate", 1.539351852E-06);
            WasteWaterRate = D(n, "WasteWaterProductionRate", 1.4247685185E-05);
            MaxSemFood = D(n, "MaxTimeWithoutFood", 1296000);
            MaxSemWater = D(n, "MaxTimeWithoutWater", 129600);
            MaxSemOxygen = D(n, "MaxTimeWithoutOxygen", 7200);
            return true;
        }

        /// <summary>Se o jogador mudou as taxas/tempos do TAC nas opções do save, usa os valores do save.</summary>
        public static void AtualizarDoSave()
        {
            FoodRate = TacSave.Numero("TAC_SettingsParms_Sec2", "FoodConsumptionRate") ?? FoodRate;
            WaterRate = TacSave.Numero("TAC_SettingsParms_Sec2", "WaterConsumptionRate") ?? WaterRate;
            OxygenRate = TacSave.Numero("TAC_SettingsParms_Sec2", "OxygenConsumptionRate") ?? OxygenRate;
            CO2Rate = TacSave.Numero("TAC_SettingsParms_Sec2", "CO2ProductionRate") ?? CO2Rate;
            WasteRate = TacSave.Numero("TAC_SettingsParms_Sec2", "WasteProductionRate") ?? WasteRate;
            WasteWaterRate = TacSave.Numero("TAC_SettingsParms_Sec2", "WasteWaterProductionRate") ?? WasteWaterRate;
            MaxSemFood = TacSave.Numero("TAC_SettingsParms_Sec3", "MaxTimeWithoutFood") ?? MaxSemFood;
            MaxSemWater = TacSave.Numero("TAC_SettingsParms_Sec3", "MaxTimeWithoutWater") ?? MaxSemWater;
            MaxSemOxygen = TacSave.Numero("TAC_SettingsParms_Sec3", "MaxTimeWithoutOxygen") ?? MaxSemOxygen;
        }

        static double D(ConfigNode n, string k, double def)
        {
            return double.TryParse(n.GetValue(k), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : def;
        }
    }

    public class SuporteVidaColonia : IKCResourceConsumer, IKCResourceProducer
    {
        const string NoSalvo = "OPM_SUPORTE_VIDA";
        const int Prioridade = -100; // consumidores de número menor recebem recursos primeiro

        static readonly Dictionary<int, SuporteVidaColonia> porColonia = new Dictionary<int, SuporteVidaColonia>();

        readonly colonyClass colonia;
        ConfigNode estado;
        double fracaoAtendida = 1.0;   // quanto do consumo foi atendido na última atualização (para os resíduos)
        Dictionary<PartResourceDefinition, double> esperado = new Dictionary<PartResourceDefinition, double>();
        double ultimoAviso = -1e9;

        SuporteVidaColonia(colonyClass c)
        {
            colonia = c;
            estado = c.sharedColonyNodes.FirstOrDefault(x => x.name == NoSalvo);
            if (estado == null)
            {
                estado = new ConfigNode(NoSalvo);
                c.sharedColonyNodes.Add(estado);
            }
            double.TryParse(estado.GetValue("fracao"), out fracaoAtendida);
            if (!estado.HasValue("fracao")) fracaoAtendida = 1.0;
        }

        /// <summary>Chamado pelo KC a cada atualização da colônia (a cada ~10 s de jogo).</summary>
        public static void Registrar(colonyClass c)
        {
            try
            {
                //Suporte à vida desligado neste save (opção "Enabled" do TAC): colonos não consomem nada.
                if (!TacSave.Ativo)
                {
                    if (KCResourceManager.otherConsumers.TryGetValue(c, out var cs))
                        foreach (var l in cs.Values) l.RemoveAll(x => x is SuporteVidaColonia);
                    if (KCResourceManager.otherProducers.TryGetValue(c, out var ps))
                        ps.RemoveAll(x => x is SuporteVidaColonia);
                    return;
                }

                Taxas.AtualizarDoSave();

                if (!porColonia.TryGetValue(c.uniqueID, out var sv) || !ReferenceEquals(sv.colonia, c))
                {
                    sv = new SuporteVidaColonia(c);
                    porColonia[c.uniqueID] = sv;
                }

                // Garante uma única instância nossa por colônia (saves diferentes podem reaproveitar o mesmo id).
                if (!KCResourceManager.otherConsumers.TryGetValue(c, out var cons))
                    KCResourceManager.otherConsumers[c] = cons = new SortedDictionary<int, List<IKCResourceConsumer>>();
                foreach (var lista in cons.Values) lista.RemoveAll(x => x is SuporteVidaColonia && !ReferenceEquals(x, sv));
                if (!cons.TryGetValue(Prioridade, out var minha)) cons[Prioridade] = minha = new List<IKCResourceConsumer>();
                if (!minha.Contains(sv)) minha.Add(sv);

                if (!KCResourceManager.otherProducers.TryGetValue(c, out var prods))
                    KCResourceManager.otherProducers[c] = prods = new List<IKCResourceProducer>();
                prods.RemoveAll(x => x is SuporteVidaColonia && !ReferenceEquals(x, sv));
                if (!prods.Contains(sv)) prods.Add(sv);
            }
            catch (Exception ex)
            {
                Debug.LogError("[OPMColonias] Falha ao registrar a colônia " + c?.Name + ": " + ex);
            }
        }

        List<ProtoCrewMember> Colonos()
        {
            return KCKerbalFacilityBase.GetAllKerbalsInColony(colonia).Keys
                .Where(k => k != null && k.rosterStatus != ProtoCrewMember.RosterStatus.Dead
                                      && k.rosterStatus != ProtoCrewMember.RosterStatus.Missing)
                .ToList();
        }

        // ---------------- Consumo ----------------
        public int ResourceConsumptionPriority => Prioridade;

        public Dictionary<PartResourceDefinition, double> ResourceConsumptionPerSecond()
        {
            int n = Colonos().Count;
            double m = Config.MultiplicadorConsumo;
            return new Dictionary<PartResourceDefinition, double>
            {
                { Taxas.Food, n * Taxas.FoodRate * m },
                { Taxas.Water, n * Taxas.WaterRate * m },
                { Taxas.Oxygen, n * Taxas.OxygenRate * m },
            };
        }

        public Dictionary<PartResourceDefinition, double> ExpectedResourceConsumption(double lastTime, double deltaTime, double currentTime)
        {
            esperado = ResourceConsumptionPerSecond().Where(kv => kv.Value > 0)
                .ToDictionary(kv => kv.Key, kv => kv.Value * deltaTime);
            return new Dictionary<PartResourceDefinition, double>(esperado);
        }

        public void ConsumeResources(double lastTime, double deltaTime, double currentTime)
        {
            fracaoAtendida = 1.0;
            Zerar("semFood"); Zerar("semWater"); Zerar("semOxygen");
            Salvar();
        }

        public Dictionary<PartResourceDefinition, double> InsufficientResources(double lastTime, double deltaTime, double currentTime,
            Dictionary<PartResourceDefinition, double> sufficientResources, Dictionary<PartResourceDefinition, double> limitingResources)
        {
            double menor = 1.0;
            foreach (var res in new[] { Taxas.Food, Taxas.Water, Taxas.Oxygen })
            {
                string chave = res == Taxas.Food ? "semFood" : res == Taxas.Water ? "semWater" : "semOxygen";
                if (limitingResources.TryGetValue(res, out var disponivel) && esperado.TryGetValue(res, out var precisa) && precisa > 0)
                {
                    double frac = Math.Max(0, Math.Min(1, disponivel / precisa));
                    menor = Math.Min(menor, frac);
                    Somar(chave, deltaTime * (1 - frac));
                }
                else Zerar(chave);
            }
            fracaoAtendida = menor;
            VerificarFalta(currentTime);
            Salvar();
            // Tudo o que estava disponível foi consumido; nada a devolver.
            return new Dictionary<PartResourceDefinition, double>();
        }

        void VerificarFalta(double agora)
        {
            var colonos = Colonos();
            if (colonos.Count == 0) return;
            Checar("semOxygen", Taxas.MaxSemOxygen, "oxigênio", colonos, agora);
            Checar("semWater", Taxas.MaxSemWater, "água", colonos, agora);
            Checar("semFood", Taxas.MaxSemFood, "comida", colonos, agora);
        }

        void Checar(string chave, double limite, string nome, List<ProtoCrewMember> colonos, double agora)
        {
            double sem = Ler(chave);
            if (sem <= 0 || colonos.Count == 0) return;

            if (Time.realtimeSinceStartup - ultimoAviso > 30)
            {
                ultimoAviso = Time.realtimeSinceStartup;
                double resta = Math.Max(0, limite - sem);
                ScreenMessages.PostScreenMessage(
                    $"<color=orange>{colonia.DisplayName}: falta {nome}! {colonos.Count} colono(s) em risco. Tempo restante: {KSPUtil.PrintTimeCompact(resta, false)}</color>",
                    8f, ScreenMessageStyle.UPPER_CENTER);
            }

            if (sem >= limite && Config.Mortes && TacSave.Hibernar)
            {
                // Opção "hibernar" do TAC: ninguém morre, os colonos só ficam parados até o recurso voltar.
                Gravar(chave, limite);
                if (Time.realtimeSinceStartup - ultimoAviso > 30)
                    ScreenMessages.PostScreenMessage($"<color=orange>{colonia.DisplayName}: colonos hibernando por falta de {nome}.</color>", 8f, ScreenMessageStyle.UPPER_CENTER);
                return;
            }

            if (sem >= limite && Config.Mortes)
            {
                var vitima = colonos[UnityEngine.Random.Range(0, colonos.Count)];
                foreach (var f in KCKerbalFacilityBase.findKerbal(colonia, vitima)) f.RemoveKerbal(vitima);
                vitima.rosterStatus = ProtoCrewMember.RosterStatus.Dead;
                colonos.Remove(vitima);
                Gravar(chave, limite * 0.9); // o próximo resiste mais 10% do limite se a falta continuar
                ScreenMessages.PostScreenMessage(
                    $"<color=red>{colonia.DisplayName}: {vitima.name} morreu por falta de {nome}.</color>", 12f, ScreenMessageStyle.UPPER_CENTER);
                Debug.Log($"[OPMColonias] {vitima.name} morreu por falta de {nome} em {colonia.Name}.");
            }
        }

        // ---------------- Produção de resíduos ----------------
        public Dictionary<PartResourceDefinition, double> ResourcesPerSecond()
        {
            int n = Colonos().Count;
            double m = Config.MultiplicadorConsumo * fracaoAtendida;
            var d = new Dictionary<PartResourceDefinition, double>();
            if (Taxas.CO2 != null) d[Taxas.CO2] = n * Taxas.CO2Rate * m;
            if (Taxas.WasteWater != null) d[Taxas.WasteWater] = n * Taxas.WasteWaterRate * m;
            if (Taxas.Waste != null) d[Taxas.Waste] = n * Taxas.WasteRate * m;
            return d;
        }

        public Dictionary<PartResourceDefinition, double> ResourceProduction(double lastTime, double deltaTime, double currentTime)
        {
            return ResourcesPerSecond().Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key, kv => kv.Value * deltaTime);
        }

        // ---------------- Estado salvo na colônia ----------------
        double Ler(string k) => double.TryParse(estado.GetValue(k), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
        void Gravar(string k, double v) => estado.SetValue(k, v.ToString("R", System.Globalization.CultureInfo.InvariantCulture), true);
        void Somar(string k, double v) => Gravar(k, Ler(k) + v);
        void Zerar(string k) => Gravar(k, 0);
        void Salvar() => Gravar("fracao", fracaoAtendida);
    }
}
