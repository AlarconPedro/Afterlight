using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace OPMColonias
{
    /// <summary>
    /// Construtor de bases: os kerbals de uma base com oficina (peça com ELWorkshop: Hub central e Cúpula do
    /// Planetary Base, oficinas do EL...) constroem módulos novos JÁ ENCAIXADOS num nó livre da base, gastando
    /// RocketParts (mesma conta de massa do Extraplanetary Launchpads). As obras ficam numa fila por nave e andam
    /// também com a nave longe (o tempo passado é compensado ao voltar).
    ///
    /// Ritmo de trabalho:
    ///  - sem TAC (ou TAC desligado no save): contínuo;
    ///  - com TAC: só de dia no local da base; ou "turnos 24h" — trabalha sem parar, mas cada kerbal consome
    ///    mais comida/água/oxigênio e produz mais resíduos (consumoExtraTurnos). Faltou suporte à vida: a obra para.
    ///
    /// Plantas: uma nave salva no VAB/SPH que comece pela mesma peça da base vira o projeto; o construtor compara a
    /// base com a planta e enfileira as peças que faltam, uma por vez, na ordem da árvore da planta.
    ///
    /// O encaixe usa o KIS (KIS_Shared.CreatePart com acoplamento), chamado por reflexão.
    /// </summary>
    public static class ConfigConstrucao
    {
        public static bool Ativo = true;
        public static double ToneladasPorHora = 0.25;   // por engenheiro nível 0
        public static double BonusPorNivel = 0.25;      // +25% por nível de engenheiro
        public static double Ajudante = 0.25;           // kerbal que não é engenheiro conta como 1/4
        public static double ConsumoExtraTurnos = 0.5;  // +50% de suporte à vida por kerbal em turnos 24h
        public static int TurnoPadrao = 0;              // 0 diurno, 1 noturno, 2 integral (só com TAC)
        public static int PrioridadePadrao = 1;         // 0 baixa, 1 média, 2 alta
        public static bool Bonecos = true;              // kerbals de enfeite em volta das obras
        public static bool Sons = true;                 // sons de obra
        public static bool UnirCanteiros = true;        // obras vizinhas alinhadas viram um canteiro só
        public static List<string> Pastas = new List<string>();
        static bool carregado;

        public static void Carregar()
        {
            if (carregado) return;
            carregado = true;
            var n = GameDatabase.Instance.GetConfigNodes("OPM_CONSTRUCAO").FirstOrDefault();
            if (n == null) return;
            bool.TryParse(n.GetValue("ativo") ?? "true", out Ativo);
            ToneladasPorHora = Num(n, "toneladasPorHora", ToneladasPorHora);
            BonusPorNivel = Num(n, "bonusPorNivel", BonusPorNivel);
            Ajudante = Num(n, "ajudante", Ajudante);
            ConsumoExtraTurnos = Num(n, "consumoExtraTurnos", ConsumoExtraTurnos);
            TurnoPadrao = Mathf.Clamp((int)Num(n, "turnoPadrao", TurnoPadrao), 0, 2);
            PrioridadePadrao = Mathf.Clamp((int)Num(n, "prioridadePadrao", PrioridadePadrao), 0, 2);
            bool b;
            if (bool.TryParse(n.GetValue("bonecos"), out b)) Bonecos = b;
            if (bool.TryParse(n.GetValue("sons"), out b)) Sons = b;
            if (bool.TryParse(n.GetValue("unirCanteiros"), out b)) UnirCanteiros = b;
            Pastas = (n.GetValue("pastas") ?? "").Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        }

        public static readonly string[] NomesTurno = { "diurno", "noturno", "integral" };

        static double Num(ConfigNode n, string k, double def)
        {
            return double.TryParse(n.GetValue(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : def;
        }
    }

    /// <summary>Uma obra na fila.</summary>
    public class Obra
    {
        public string Peca;          // nome da peça (AvailablePart.name)
        public uint Alvo;            // persistentId da peça da base onde encaixa
        public string NoAlvo;        // nó da peça da base ("srfAttach" = encaixe de superfície)
        public string NoOrigem;      // nó da peça nova
        public float Giro;           // giro em graus em torno do eixo do encaixe
        public bool Relativo;        // posição relativa vinda da planta (PosRel/RotRel)
        public Vector3 PosRel;
        public Quaternion RotRel = Quaternion.identity;
        public double Custo;         // trabalho total, em RocketParts equivalentes à massa da peça (massa / densidade das RP)
        public double Feito;         // trabalho feito, na mesma unidade
        public double Avancado;      // parte da massa em componentes avançados (receita do EL da peça); o resto é RocketParts
        public bool DaPlanta;
        public int Prioridade = 1;   // 0 baixa, 1 média, 2 alta
        public int Manual = -1;      // -1 = automático; senão kerbals pedidos à mão
        public bool Pausada;
        // calculados a cada passo (não vão no save)
        public int Kerbals;
        public double RitmoAtual;    // t/h
        public string Estado = "";

        public static readonly string[] NomesPrioridade = { "baixa", "média", "alta" };
        public static int Peso(int prioridade) { return prioridade <= 0 ? 1 : prioridade == 1 ? 2 : 3; }
        public bool Pronta { get { return Feito >= Custo - 1e-6; } }

        static double Dens(string r, double padrao) { return PartResourceLibrary.Instance?.GetDefinition(r)?.density ?? padrao; }
        /// <summary>Componentes avançados por unidade de trabalho.</summary>
        public double PorUnidadeAv { get { return Avancado <= 0 ? 0 : Avancado * Dens("RocketParts", 0.0025) / Dens(MetaisRaros.Componentes, 0.00378); } }
        public double PorUnidadeRP { get { return 1 - Math.Max(0, Avancado); } }
        public double CustoRP { get { return Custo * PorUnidadeRP; } }
        public double CustoAv { get { return Custo * PorUnidadeAv; } }
        public string TextoCusto(bool faltando = false)
        {
            double f = faltando ? Math.Max(0, Custo - Feito) : Custo;
            return $"{f * PorUnidadeRP:F0} RP" + (Avancado > 0 ? $" + {f * PorUnidadeAv:F0} comp. avançados" : "");
        }

        /// <summary>Tempo de trabalho que falta (s) no ritmo atual; infinito se ninguém trabalha nela.</summary>
        public double Falta()
        {
            var dens = PartResourceLibrary.Instance.GetDefinition("RocketParts")?.density ?? 0.005;
            return RitmoAtual > 0 ? (Custo - Feito) * dens / RitmoAtual * 3600 : double.PositiveInfinity;
        }

        public ConfigNode Salvar()
        {
            var n = new ConfigNode("OBRA");
            n.AddValue("peca", Peca); n.AddValue("alvo", Alvo); n.AddValue("noAlvo", NoAlvo ?? "");
            n.AddValue("noOrigem", NoOrigem ?? ""); n.AddValue("giro", Giro.ToString(CultureInfo.InvariantCulture));
            n.AddValue("relativo", Relativo); n.AddValue("posRel", KSPUtil.WriteVector(PosRel)); n.AddValue("rotRel", KSPUtil.WriteQuaternion(RotRel));
            n.AddValue("custo", Custo.ToString("R", CultureInfo.InvariantCulture));
            n.AddValue("feito", Feito.ToString("R", CultureInfo.InvariantCulture));
            n.AddValue("daPlanta", DaPlanta);
            n.AddValue("avancado", Avancado.ToString("R", CultureInfo.InvariantCulture));
            n.AddValue("prioridade", Prioridade); n.AddValue("manual", Manual); n.AddValue("pausada", Pausada);
            return n;
        }

        public static Obra Ler(ConfigNode n)
        {
            var o = new Obra { Peca = n.GetValue("peca"), NoAlvo = n.GetValue("noAlvo"), NoOrigem = n.GetValue("noOrigem") };
            uint.TryParse(n.GetValue("alvo"), out o.Alvo);
            float.TryParse(n.GetValue("giro"), NumberStyles.Float, CultureInfo.InvariantCulture, out o.Giro);
            bool.TryParse(n.GetValue("relativo"), out o.Relativo);
            if (n.HasValue("posRel")) o.PosRel = KSPUtil.ParseVector3(n.GetValue("posRel"));
            if (n.HasValue("rotRel")) o.RotRel = KSPUtil.ParseQuaternion(n.GetValue("rotRel"));
            double.TryParse(n.GetValue("custo"), NumberStyles.Float, CultureInfo.InvariantCulture, out o.Custo);
            double.TryParse(n.GetValue("feito"), NumberStyles.Float, CultureInfo.InvariantCulture, out o.Feito);
            bool.TryParse(n.GetValue("daPlanta"), out o.DaPlanta);
            double.TryParse(n.GetValue("avancado"), NumberStyles.Float, CultureInfo.InvariantCulture, out o.Avancado);
            if (!int.TryParse(n.GetValue("prioridade"), out o.Prioridade)) o.Prioridade = 1;
            if (!int.TryParse(n.GetValue("manual"), out o.Manual)) o.Manual = -1;
            bool.TryParse(n.GetValue("pausada"), out o.Pausada);
            return o;
        }
    }

    /// <summary>Botão "Obras da base" no menu (clique direito) das peças com oficina.</summary>
    public class OPMConstrutorBase : PartModule
    {
        [KSPField(guiActive = true, guiName = "Obra")]
        public string situacao = "nenhuma";

        [KSPEvent(guiActive = true, guiName = "Obras da base")]
        public void AbrirObras()
        {
            JanelaObras.Abrir(vessel, part);
        }

        public override void OnUpdate()
        {
            var m = vessel?.FindVesselModuleImplementing<OPMObras>();
            if (m != null) situacao = m.Resumo();
        }
    }

    /// <summary>Fila de obras de uma nave (salva junto com a nave).</summary>
    public class OPMObras : VesselModule
    {
        public readonly List<Obra> Fila = new List<Obra>();
        public int Turno = -1;       // -1 = padrão do painel; 0 diurno, 1 noturno, 2 integral (só faz diferença com TAC)
        public int TurnoEfetivo { get { return Turno >= 0 ? Turno : ConfigConstrucao.TurnoPadrao; } }
        public bool Turnos { get { return TurnoEfetivo == 2; } set { Turno = value ? 2 : 0; } }
        public string Planta = "";   // caminho do .craft que a base segue
        public string Aviso = "";
        double ultimoUT = -1;

        protected override void OnSave(ConfigNode node)
        {
            node.AddValue("turno", Turno);
            node.AddValue("planta", Planta ?? "");
            node.AddValue("ultimoUT", ultimoUT.ToString("R", CultureInfo.InvariantCulture));
            foreach (var o in Fila) node.AddNode(o.Salvar());
        }

        protected override void OnLoad(ConfigNode node)
        {
            Fila.Clear();
            if (!int.TryParse(node.GetValue("turno"), out Turno))
            {   // saves antigos: "turnos = True" era o 24h
                bool.TryParse(node.GetValue("turnos"), out var t24); Turno = t24 ? 2 : -1;
            }
            Planta = node.GetValue("planta") ?? "";
            if (!double.TryParse(node.GetValue("ultimoUT"), NumberStyles.Float, CultureInfo.InvariantCulture, out ultimoUT)) ultimoUT = -1;
            foreach (var n in node.GetNodes("OBRA")) Fila.Add(Obra.Ler(n));
        }

        public static bool ComTAC { get { return Taxas.Food != null && TacSave.Ativo; } }

        public string Modo()
        {
            if (!ComTAC) return "contínuo";
            return TurnoEfetivo == 2 ? "integral (turnos 24h)" : TurnoEfetivo == 1 ? "noturno" : "diurno";
        }

        public string Resumo()
        {
            if (Fila.Count == 0) return string.IsNullOrEmpty(Aviso) ? "nenhuma" : Aviso;
            var o = Fila.Where(x => !x.Pausada).OrderByDescending(x => x.Prioridade).FirstOrDefault() ?? Fila[0];
            var t = PartLoader.getPartInfoByName(o.Peca)?.title ?? o.Peca;
            var mais = Fila.Count > 1 ? $" (+{Fila.Count - 1})" : "";
            if (o.Pronta) return t + ": pronta, instalando" + mais;
            return $"{t} {100 * o.Feito / Math.Max(o.Custo, 1e-9):F0}%" + mais + (string.IsNullOrEmpty(Aviso) ? "" : " (" + Aviso + ")");
        }

        void FixedUpdate()
        {
            if (!HighLogic.LoadedSceneIsFlight || vessel == null || !ConfigConstrucao.Ativo) return;
            double agora = Planetarium.GetUniversalTime();
            if (ultimoUT < 0 || Fila.Count == 0 && string.IsNullOrEmpty(Planta)) { ultimoUT = agora; return; }
            double dt = agora - ultimoUT;
            if (dt <= 0) return;
            ultimoUT = agora;
            if (!Fila.Any(x => x.DaPlanta) && !string.IsNullOrEmpty(Planta) && vessel.loaded && !vessel.packed && Time.time > esperaAte) PlantaBase.ProximaObra(this);
            if (Fila.Count == 0) return;
            Trabalhar(dt);
            var o = Fila.FirstOrDefault(x => x.Pronta);
            if (o != null && vessel.loaded && !vessel.packed && Time.time > esperaAte)
                Instalar(o);
        }

        public List<ProtoCrewMember> Tripulacao()
        {
            return (vessel.loaded ? vessel.GetVesselCrew() : vessel.protoVessel?.GetVesselCrew()) ?? new List<ProtoCrewMember>();
        }

        static double Produtividade(ProtoCrewMember k)
        {
            return k.trait == "Engineer" ? 1 + ConfigConstrucao.BonusPorNivel * k.experienceLevel : ConfigConstrucao.Ajudante;
        }

        /// <summary>Produtividade da tripulação inteira (toneladas/hora).</summary>
        public double Ritmo(out int kerbals)
        {
            var tripulacao = Tripulacao();
            kerbals = tripulacao.Count;
            return tripulacao.Sum(Produtividade) * ConfigConstrucao.ToneladasPorHora;
        }

        /// <summary>Kerbals sem obra depois da última divisão.</summary>
        public int Livres;

        public void Alocar() { Livres = Dividir(Fila, Tripulacao().Select(Produtividade).ToList()); }

        /// <summary>
        /// Divide os kerbals entre as obras: primeiro as que têm quantidade pedida à mão; o resto vai para as automáticas
        /// na proporção da prioridade (alta 3, média 2, baixa 1 — método de D'Hondt), sem passar do que cabe em volta de
        /// cada obra. Os melhores (engenheiros mais experientes) vão para as obras de prioridade maior.
        /// Preenche Kerbals/RitmoAtual/Estado de cada obra e devolve quantos ficaram livres.
        /// </summary>
        public static int Dividir(List<Obra> fila, List<double> produtividades)
        {
            var prods = produtividades.OrderByDescending(x => x).ToList();
            foreach (var o in fila) { o.Kerbals = 0; o.RitmoAtual = 0; o.Estado = o.Pausada ? "parada" : ""; }
            var ativas = fila.Where(o => !o.Pausada && !o.Pronta).ToList();
            int livres = prods.Count;
            foreach (var o in ativas.Where(o => o.Manual >= 0).OrderByDescending(o => o.Prioridade))
            {
                int k = Math.Min(Math.Min(o.Manual, Limite(o)), livres);
                o.Kerbals = k; livres -= k;
            }
            var auto = ativas.Where(o => o.Manual < 0).ToList();
            while (livres > 0)
            {
                Obra melhor = null; double mv = -1;
                foreach (var o in auto)
                {
                    if (o.Kerbals >= Limite(o)) continue;
                    double v = Obra.Peso(o.Prioridade) / (o.Kerbals + 1.0);
                    if (v > mv + 1e-9) { mv = v; melhor = o; }
                }
                if (melhor == null) break;
                melhor.Kerbals++; livres--;
            }
            int idx = 0;
            foreach (var o in ativas.OrderByDescending(o => o.Prioridade))
            {
                double r = 0;
                for (int i = 0; i < o.Kerbals && idx < prods.Count; i++) r += prods[idx++];
                o.RitmoAtual = r * ConfigConstrucao.ToneladasPorHora;
                if (o.Kerbals == 0) o.Estado = "esperando kerbal";
            }
            return livres;
        }

        public static List<double> Produtividades(IEnumerable<ProtoCrewMember> tripulacao) { return tripulacao.Select(Produtividade).ToList(); }

        /// <summary>
        /// Simula a fila até o fim com estas produtividades (sem faltar RocketParts): devolve o tempo de trabalho (s) em
        /// que cada obra termina, na ordem da fila (infinito = nunca, ex.: parada). Não mexe nas obras de verdade.
        /// </summary>
        public static double[] Simular(List<Obra> fila, List<double> produtividades)
        {
            var copia = fila.Select(o => new Obra { Peca = o.Peca, Custo = o.Custo, Feito = o.Feito, Prioridade = o.Prioridade, Manual = o.Manual, Pausada = o.Pausada }).ToList();
            var fim = new double[fila.Count];
            for (int i = 0; i < fim.Length; i++) fim[i] = copia[i].Pronta ? 0 : double.PositiveInfinity;
            var dens = PartResourceLibrary.Instance.GetDefinition("RocketParts")?.density ?? 0.005;
            double t = 0;
            for (int passo = 0; passo < 200; passo++)
            {
                Dividir(copia, produtividades);
                double prox = double.PositiveInfinity;
                foreach (var o in copia) if (!o.Pronta && o.RitmoAtual > 0) prox = Math.Min(prox, (o.Custo - o.Feito) * dens / o.RitmoAtual * 3600);
                if (double.IsInfinity(prox)) break;
                t += prox;
                for (int i = 0; i < copia.Count; i++)
                {
                    var o = copia[i];
                    if (o.Pronta || o.RitmoAtual <= 0) continue;
                    o.Feito = Math.Min(o.Custo, o.Feito + o.RitmoAtual / 3600 * prox / dens);
                    if (o.Custo - o.Feito < 1e-6) { o.Feito = o.Custo; fim[i] = t; }
                }
            }
            return fim;
        }

        static readonly Dictionary<string, int> limites = new Dictionary<string, int>();
        /// <summary>Quantos kerbals cabem trabalhando em volta da obra (pela área do andaime).</summary>
        public static int Limite(Obra o)
        {
            if (!limites.TryGetValue(o.Peca, out var l)) { l = CalcularLimite(o.Peca); limites[o.Peca] = l; }
            return l;
        }

        static int CalcularLimite(string nome)
        {
            var av = PartLoader.getPartInfoByName(nome);
            if (av == null) return 1;
            float area = 4;
            try
            {
                var g = Visual.ModeloPeca(av);
                var b = Visual.Limites(g);
                UnityEngine.Object.DestroyImmediate(g);
                var s = new[] { b.size.x, b.size.y, b.size.z }.OrderByDescending(x => x).ToArray();
                area = (s[0] + 1f) * (s[1] + 1f);   // as duas maiores medidas + 50 cm de andaime de cada lado
            }
            catch { }
            return LimitePorArea(area);
        }

        public static int LimitePorArea(float a) { return a < 4 ? 1 : a < 10 ? 2 : a < 25 ? 3 : a < 45 ? 4 : a < 70 ? 5 : 6; }

        /// <summary>Muda à mão a quantidade de kerbals de uma obra (+1/-1); começa da quantidade que ela já tem.</summary>
        public string PedirKerbal(Obra o, int delta)
        {
            Alocar();
            int atual = o.Kerbals;
            int novo = Math.Max(0, atual + delta);
            if (delta > 0)
            {
                if (novo > Limite(o)) return "não cabe mais ninguém em volta dessa obra";
                if (Livres <= 0)
                {   // tira de uma obra automática de prioridade menor ou igual
                    var doadora = Fila.Where(x => x != o && x.Manual < 0 && x.Kerbals > 0).OrderBy(x => x.Prioridade).FirstOrDefault();
                    if (doadora == null) return "nenhum kerbal livre";
                }
            }
            o.Manual = novo;
            Alocar();
            return null;
        }

        public bool Dia()
        {
            var corpo = vessel.mainBody;
            var estrela = corpo;
            while (estrela != null && !estrela.isStar && estrela.referenceBody != null && estrela.referenceBody != estrela) estrela = estrela.referenceBody;
            if (estrela == null || estrela == corpo) return true;
            Vector3d pos = vessel.GetWorldPos3D();
            Vector3d cima = (pos - corpo.position).normalized;
            return Vector3d.Dot(cima, (estrela.position - pos).normalized) > 0;
        }

        void Trabalhar(double dt)
        {
            Alocar();
            if (Fila.All(o => o.Pausada || o.Pronta)) { Aviso = Fila.Any(o => o.Pausada) ? "obras paradas" : ""; return; }
            var densidade = PartResourceLibrary.Instance.GetDefinition("RocketParts")?.density ?? 0.005;
            int trabalhando = Fila.Sum(o => o.Kerbals);
            if (trabalhando == 0) { Aviso = "sem kerbals"; return; }
            bool tac = ComTAC;
            // Fração do intervalo em que se trabalha: contínuo/turnos = tudo; só de dia = o sol acima do horizonte
            // (intervalos longos, com a nave longe, contam metade).
            double fracao = 1;
            if (tac && TurnoEfetivo != 2) fracao = dt > 600 ? 0.5 : (Dia() == (TurnoEfetivo == 0) ? 1 : 0);
            if (fracao <= 0) { Aviso = TurnoEfetivo == 0 ? "noite: kerbals descansando" : "dia: turma da noite descansando"; return; }
            double tempo = dt * fracao;
            // Turnos 24h: suporte à vida extra de quem está trabalhando; se faltar, para.
            if (tac && Turnos && ConfigConstrucao.ConsumoExtraTurnos > 0)
            {
                double f = trabalhando * ConfigConstrucao.ConsumoExtraTurnos * tempo;
                if (Recursos.Total(vessel, Taxas.Food.name) < Taxas.FoodRate * f || Recursos.Total(vessel, Taxas.Water.name) < Taxas.WaterRate * f
                    || Recursos.Total(vessel, Taxas.Oxygen.name) < Taxas.OxygenRate * f)
                { Aviso = "turnos parados: falta comida/água/oxigênio"; return; }
                Recursos.Consumir(vessel, Taxas.Food.name, Taxas.FoodRate * f);
                Recursos.Consumir(vessel, Taxas.Water.name, Taxas.WaterRate * f);
                Recursos.Consumir(vessel, Taxas.Oxygen.name, Taxas.OxygenRate * f);
                if (Taxas.CO2 != null) Recursos.Produzir(vessel, Taxas.CO2.name, Taxas.CO2Rate * f);
                if (Taxas.Waste != null) Recursos.Produzir(vessel, Taxas.Waste.name, Taxas.WasteRate * f);
                if (Taxas.WasteWater != null) Recursos.Produzir(vessel, Taxas.WasteWater.name, Taxas.WasteWaterRate * f);
            }
            Aviso = "";
            // material (RocketParts + componentes avançados) vai primeiro para as obras de prioridade maior
            foreach (var o in Fila.Where(o => o.Kerbals > 0).OrderByDescending(o => o.Prioridade).ToList())
            {
                double quer = Math.Min(o.Custo - o.Feito, o.RitmoAtual / 3600.0 * tempo / densidade);
                if (quer <= 0) continue;
                double fator = 1; string falta = null;
                double rp = quer * o.PorUnidadeRP, av = quer * o.PorUnidadeAv;
                if (rp > 0) { double t = Recursos.Total(vessel, "RocketParts"); if (t < rp) { fator = t / rp; falta = "sem RocketParts"; } }
                if (av > 0) { double t = Recursos.Total(vessel, MetaisRaros.Componentes); if (t < av * fator) { fator = t / av; falta = "sem componentes avançados"; } }
                fator = Math.Max(0, Math.Min(1, fator));
                if (rp > 0) Recursos.Consumir(vessel, "RocketParts", rp * fator);
                if (av > 0) Recursos.Consumir(vessel, MetaisRaros.Componentes, av * fator);
                o.Feito += quer * fator;
                if (falta != null && fator < 0.999) { o.Estado = falta; Aviso = falta; }
            }
        }

        float esperaAte;   // depois de instalar, espera o KIS terminar o acoplamento antes da próxima

        void Instalar(Obra o)
        {
            var alvo = vessel.parts.FirstOrDefault(p => p.persistentId == o.Alvo);
            if (alvo == null) { Aviso = "a peça de encaixe não existe mais"; Devolver(o); Fila.RemoveAt(0); return; }
            esperaAte = Time.time + 5f;
            var ondeSom = alvo.transform.position;
            string erro = KISPonte.Construir(o, alvo, () =>
            {
                try
                {   // som de peça encaixada (KIS) + reparo (jogo base) no lugar da obra
                    foreach (var c in new[] { "KIS/Sounds/attachPart", "Squad/Sounds/repairKit_repair2" })
                    { var clip = Bonecos.Clip(c); if (clip != null) AudioSource.PlayClipAtPoint(clip, ondeSom, GameSettings.SHIP_VOLUME); }
                }
                catch { }
                ScreenMessages.PostScreenMessage($"Obra concluída: {PartLoader.getPartInfoByName(o.Peca)?.title}", 6f, ScreenMessageStyle.UPPER_CENTER);
            });
            if (erro != null)
            {
                Aviso = erro;
                ScreenMessages.PostScreenMessage("Obra não instalada: " + erro, 8f, ScreenMessageStyle.UPPER_CENTER);
                Devolver(o);
            }
            Fila.Remove(o);
        }

        /// <summary>Devolve o que já foi gasto (cancelar ou falhar).</summary>
        public void Devolver(Obra o)
        {
            if (o.Feito > 0)
            {
                Recursos.Produzir(vessel, "RocketParts", o.Feito * o.PorUnidadeRP);
                if (o.Avancado > 0) Recursos.Produzir(vessel, MetaisRaros.Componentes, o.Feito * o.PorUnidadeAv);
            }
            o.Feito = 0;
        }
    }

    /// <summary>Recursos de uma nave carregada ou não (lê/escreve nos snapshots quando longe).</summary>
    public static class Recursos
    {
        public static double Total(Vessel v, string nome)
        {
            double t = 0;
            if (v.loaded) { foreach (var p in v.parts) { var r = p.Resources[nome]; if (r != null && r.flowState) t += r.amount; } }
            else if (v.protoVessel != null)
                foreach (var pp in v.protoVessel.protoPartSnapshots) foreach (var r in pp.resources) if (r.resourceName == nome && r.flowState) t += r.amount;
            return t;
        }

        public static double Consumir(Vessel v, string nome, double quanto)
        {
            double falta = quanto;
            if (v.loaded)
            {
                foreach (var p in v.parts)
                {
                    var r = p.Resources[nome];
                    if (r == null || !r.flowState || r.amount <= 0) continue;
                    double d = Math.Min(r.amount, falta); r.amount -= d; falta -= d;
                    if (falta <= 0) break;
                }
            }
            else if (v.protoVessel != null)
            {
                foreach (var pp in v.protoVessel.protoPartSnapshots)
                    foreach (var r in pp.resources)
                    {
                        if (r.resourceName != nome || !r.flowState || r.amount <= 0) continue;
                        double d = Math.Min(r.amount, falta); r.amount -= d; falta -= d;
                        if (falta <= 0) return quanto;
                    }
            }
            return quanto - Math.Max(0, falta);
        }

        public static double Produzir(Vessel v, string nome, double quanto)
        {
            double sobra = quanto;
            if (v.loaded)
            {
                foreach (var p in v.parts)
                {
                    var r = p.Resources[nome];
                    if (r == null || !r.flowState) continue;
                    double d = Math.Min(r.maxAmount - r.amount, sobra); if (d <= 0) continue;
                    r.amount += d; sobra -= d;
                    if (sobra <= 0) break;
                }
            }
            else if (v.protoVessel != null)
            {
                foreach (var pp in v.protoVessel.protoPartSnapshots)
                    foreach (var r in pp.resources)
                    {
                        if (r.resourceName != nome || !r.flowState) continue;
                        double d = Math.Min(r.maxAmount - r.amount, sobra); if (d <= 0) continue;
                        r.amount += d; sobra -= d;
                        if (sobra <= 0) return quanto;
                    }
            }
            return quanto - Math.Max(0, sobra);
        }
    }

    /// <summary>Chamada ao KIS por reflexão: cria a peça e acopla na base.</summary>
    public static class KISPonte
    {
        static MethodInfo criar;
        static object utilNos;
        static MethodInfo snapshot;
        static Type tipoPronto;
        static bool procurado;

        public static bool Disponivel { get { Procurar(); return criar != null && snapshot != null; } }

        static void Procurar()
        {
            if (procurado) return;
            procurado = true;
            var asm = AssemblyLoader.loadedAssemblies.FirstOrDefault(a => a.name == "KIS")?.assembly;
            if (asm == null) { Debug.Log("[OPM Construção] KIS não encontrado"); return; }
            var shared = asm.GetType("KIS.KIS_Shared");
            tipoPronto = asm.GetType("KIS.KIS_Shared+OnPartReady");
            criar = shared?.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(m => m.Name == "CreatePart" && m.GetParameters().Length == 9 && m.GetParameters()[0].ParameterType == typeof(ConfigNode));
            var impl = asm.GetType("KISAPIv1.PartNodeUtilsImpl");
            if (impl != null) { utilNos = Activator.CreateInstance(impl); snapshot = impl.GetMethod("PartSnapshot", new[] { typeof(Part) }); }
            Debug.Log($"[OPM Construção] KIS: CreatePart={criar != null} PartSnapshot={snapshot != null}");
        }

        /// <summary>Calcula posição/rotação da peça nova encaixada no nó do alvo.</summary>
        public static bool Pose(Obra o, Part alvo, AvailablePart av, out Vector3 pos, out Quaternion rot, out AttachNode noAlvo)
        {
            pos = Vector3.zero; rot = Quaternion.identity; noAlvo = null;
            var pre = av.partPrefab;
            if (o.Relativo)
            {
                pos = alvo.transform.position + alvo.transform.rotation * o.PosRel;
                rot = alvo.transform.rotation * o.RotRel;
                if (o.NoAlvo != "srfAttach") noAlvo = alvo.FindAttachNode(o.NoAlvo);
                return true;
            }
            noAlvo = alvo.FindAttachNode(o.NoAlvo);
            var noOrig = pre.FindAttachNode(o.NoOrigem);
            if (noAlvo == null || noOrig == null) return false;
            Vector3 pAlvo = alvo.transform.TransformPoint(noAlvo.position);
            Vector3 dAlvo = alvo.transform.TransformDirection(noAlvo.orientation).normalized;
            Vector3 dOrig = noOrig.orientation.normalized;
            rot = Quaternion.FromToRotation(dOrig, -dAlvo);
            // Rolagem: mantém o "em pé" da peça nova alinhado com o da peça da base (módulos de solo ficam de pé).
            Vector3 ref0 = Mathf.Abs(Vector3.Dot(dOrig, Vector3.up)) < 0.9f ? Vector3.up : Vector3.forward;
            Vector3 cimaNovo = Vector3.ProjectOnPlane(rot * ref0, dAlvo);
            Vector3 cimaBase = Vector3.ProjectOnPlane(Mathf.Abs(Vector3.Dot(dAlvo, alvo.transform.up)) < 0.9f ? alvo.transform.up : alvo.transform.forward, dAlvo);
            if (cimaNovo.sqrMagnitude > 1e-6f && cimaBase.sqrMagnitude > 1e-6f)
                rot = Quaternion.AngleAxis(Vector3.SignedAngle(cimaNovo, cimaBase, dAlvo), dAlvo) * rot;
            rot = Quaternion.AngleAxis(o.Giro, dAlvo) * rot;
            pos = pAlvo - rot * noOrig.position;
            return true;
        }

        /// <summary>Cria e encaixa. Devolve texto de erro ou null.</summary>
        public static string Construir(Obra o, Part alvo, Action pronto)
        {
            Procurar();
            if (criar == null || snapshot == null) return "KIS não encontrado";
            var av = PartLoader.getPartInfoByName(o.Peca);
            if (av == null) return "peça não existe: " + o.Peca;
            if (!Pose(o, alvo, av, out var pos, out var rot, out var noAlvo)) return "nó de encaixe não encontrado";
            if (noAlvo != null && noAlvo.attachedPart != null) return "o nó já está ocupado";
            var cfg = (ConfigNode)snapshot.Invoke(utilNos, new object[] { av.partPrefab });
            foreach (var r in cfg.GetNodes("RESOURCE")) r.SetValue("amount", "0");   // a peça nasce vazia
            Delegate cb = null;
            if (tipoPronto != null)
            {
                var m = typeof(KISPonte).GetMethod(nameof(AoFicarPronta), BindingFlags.NonPublic | BindingFlags.Static);
                cb = Delegate.CreateDelegate(tipoPronto, m);
                acaoPronta = pronto;
            }
            try
            {
                criar.Invoke(null, new object[] { cfg, pos, rot, alvo, alvo, string.IsNullOrEmpty(o.NoOrigem) ? "srfAttach" : o.NoOrigem, noAlvo, cb, false });
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return "falha ao criar a peça (" + (e.InnerException ?? e).GetType().Name + ")";
            }
            Debug.Log($"[OPM Construção] {o.Peca} encaixada em {alvo.partInfo.name}/{o.NoAlvo}");
            return null;
        }

        static Action acaoPronta;
        static void AoFicarPronta(Part p) { var a = acaoPronta; acaoPronta = null; a?.Invoke(); }
    }

    /// <summary>Plantas: compara a base com uma nave salva e enfileira a próxima peça que falta.</summary>
    public static class PlantaBase
    {
        public class PecaPlanta
        {
            public string Id, Nome;
            public Vector3 Pos; public Quaternion Rot;
            public PecaPlanta Pai; public string NoPai, NoProprio; public bool Superficie;
            public List<PecaPlanta> Filhos = new List<PecaPlanta>();
        }

        public static IEnumerable<string> Arquivos()
        {
            var raiz = Path.Combine(KSPUtil.ApplicationRootPath, "saves", HighLogic.SaveFolder, "Ships");
            foreach (var d in new[] { "VAB", "SPH" })
            {
                var p = Path.Combine(raiz, d);
                if (Directory.Exists(p)) foreach (var f in Directory.GetFiles(p, "*.craft")) yield return f;
            }
        }

        public static PecaPlanta Ler(string arquivo)
        {
            var n = ConfigNode.Load(arquivo);
            if (n == null) return null;
            var nos = n.GetNodes("PART");
            if (nos.Length == 0) return null;
            var porId = new Dictionary<string, PecaPlanta>();
            foreach (var p in nos)
            {
                var id = p.GetValue("part");
                var nome = id.Substring(0, id.LastIndexOf('_') > 0 ? id.LastIndexOf('_') : id.Length);
                porId[id] = new PecaPlanta { Id = id, Nome = nome, Pos = KSPUtil.ParseVector3(p.GetValue("pos")), Rot = KSPUtil.ParseQuaternion(p.GetValue("rot")) };
            }
            foreach (var p in nos)
            {
                var pai = porId[p.GetValue("part")];
                foreach (var l in p.GetValues("link"))
                {
                    if (!porId.TryGetValue(l, out var f)) continue;
                    f.Pai = pai; pai.Filhos.Add(f);
                    var cn = nos.First(x => x.GetValue("part") == l);
                    var srf = cn.GetValue("srfN");
                    if (srf != null && srf.Split(',').Length > 1 && srf.Split(',')[1].Trim() == pai.Id) { f.Superficie = true; f.NoProprio = "srfAttach"; f.NoPai = "srfAttach"; }
                    else
                    {
                        f.NoProprio = cn.GetValues("attN").Select(a => a.Split(',')).Where(a => a.Length > 1 && a[1].Trim() == pai.Id).Select(a => a[0].Trim()).FirstOrDefault();
                        f.NoPai = p.GetValues("attN").Select(a => a.Split(',')).Where(a => a.Length > 1 && a[1].Trim() == l).Select(a => a[0].Trim()).FirstOrDefault();
                        if (f.NoProprio == null || f.NoPai == null) { f.Superficie = true; f.NoProprio = "srfAttach"; f.NoPai = "srfAttach"; }
                    }
                }
            }
            return porId[nos[0].GetValue("part")];
        }

        /// <summary>Peça da base que corresponde a uma peça da planta já ligada ao "pai" encontrado.</summary>
        static Part Achar(Part pai, PecaPlanta pp, PecaPlanta paiPlanta)
        {
            if (!pp.Superficie)
            {
                var no = pai.FindAttachNode(pp.NoPai);
                if (no?.attachedPart != null && no.attachedPart.partInfo.name == pp.Nome) return no.attachedPart;
                return null;
            }
            // superfície: peça com o mesmo nome presa ao pai, perto da posição esperada
            Vector3 esperado = pai.transform.position + pai.transform.rotation * (Quaternion.Inverse(paiPlanta.Rot) * (pp.Pos - paiPlanta.Pos));
            return pai.vessel.parts.FirstOrDefault(p => p.partInfo.name == pp.Nome && (p.parent == pai || pai.parent == p)
                && (p.transform.position - esperado).sqrMagnitude < 0.25f);
        }

        /// <summary>Enfileira a próxima peça que falta (ou encerra a planta). Devolve texto de situação.</summary>
        public static string ProximaObra(OPMObras m)
        {
            var raiz = File.Exists(m.Planta) ? Ler(m.Planta) : null;
            if (raiz == null) { m.Planta = ""; return m.Aviso = "planta não encontrada"; }
            var v = m.Vessel;
            var inicio = v.parts.FirstOrDefault(p => p.partInfo.name == raiz.Nome && p.FindModuleImplementing<OPMConstrutorBase>() != null)
                         ?? v.parts.FirstOrDefault(p => p.partInfo.name == raiz.Nome);
            if (inicio == null) { m.Planta = ""; return m.Aviso = "a planta tem que começar pela mesma peça da base"; }
            var fila = new Queue<KeyValuePair<PecaPlanta, Part>>();
            fila.Enqueue(new KeyValuePair<PecaPlanta, Part>(raiz, inicio));
            int faltam = 0; Obra proxima = null;
            while (fila.Count > 0)
            {
                var par = fila.Dequeue();
                foreach (var f in par.Key.Filhos)
                {
                    var achou = Achar(par.Value, f, par.Key);
                    if (achou != null) { fila.Enqueue(new KeyValuePair<PecaPlanta, Part>(f, achou)); continue; }
                    faltam += Contar(f);
                    if (proxima == null)
                    {
                        var av = PartLoader.getPartInfoByName(f.Nome);
                        if (av == null) continue;
                        proxima = new Obra
                        {
                            Peca = f.Nome, Alvo = par.Value.persistentId, NoAlvo = f.NoPai, NoOrigem = f.NoProprio, DaPlanta = true, Relativo = true,
                            PosRel = Quaternion.Inverse(par.Key.Rot) * (f.Pos - par.Key.Pos), RotRel = Quaternion.Inverse(par.Key.Rot) * f.Rot,
                            Custo = JanelaObras.Custo(av), Avancado = MetaisRaros.ParteAvancada(av),
                        };
                    }
                }
            }
            if (proxima == null) { m.Planta = ""; ScreenMessages.PostScreenMessage("Planta concluída!", 6f, ScreenMessageStyle.UPPER_CENTER); return m.Aviso = "planta concluída"; }
            m.Fila.Add(proxima);
            return m.Aviso = $"planta: faltam {faltam} peças";
        }

        static int Contar(PecaPlanta p) { return 1 + p.Filhos.Sum(Contar); }
    }

    /// <summary>Ícones das categorias do VAB (os do jogo, achados na memória; senão os ícones de pesquisa do jogo).</summary>
    public static class IconeCategoria
    {
        static Dictionary<string, Texture> cache;
        // ícones de filtro no estilo do VAB (cópias do Planetary Base); o que faltar vem dos ícones de pesquisa do jogo
        static readonly Dictionary<string, string[]> nomes = new Dictionary<string, string[]>
        {
            { "Pods", new[] { "K:pods", "S:RDicon_commandmodules" } }, { "FuelTank", new[] { "K:fueltank", "S:R&D_node_icon_fuelsystems" } },
            { "Engine", new[] { "K:engine", "S:R&D_node_icon_generalrocketry" } }, { "Control", new[] { "S:R&D_node_icon_flightcontrol" } },
            { "Structural", new[] { "K:construction", "S:R&D_node_icon_generalconstruction" } }, { "Coupling", new[] { "K:coupling", "S:R&D_node_icon_advconstruction" } },
            { "Payload", new[] { "K:payload", "S:RDicon_largeVolumeContainment" } }, { "Aero", new[] { "S:R&D_node_icon_aerodynamicsystems" } },
            { "Ground", new[] { "K:ground", "S:R&D_node_icon_landing" } }, { "Thermal", new[] { "K:thermal", "S:active_radiator" } },
            { "Electrical", new[] { "K:electrical", "S:R&D_node_icon_electrics" } }, { "Communication", new[] { "S:R&D_node_icon_electronics" } },
            { "Science", new[] { "K:science", "S:R&D_node_icon_sciencetech" } }, { "Cargo", new[] { "K:cargo", "S:cargo_part" } },
            { "Utility", new[] { "K:utility", "S:R&D_node_icon_specializedconstruction" } }, { "Robotics", new[] { "S:R&D_node_icon_robotics" } },
            { "base", new[] { "E:ExtraplanetaryLaunchpads/Textures/icon_filter_n", "S:R&D_node_icon_advconstruction" } }, { "all", new[] { "S:R&D_node_icon_start" } },
        };

        public static Texture De(string chave)
        {
            if (cache == null)
            {
                cache = new Dictionary<string, Texture>();
                foreach (var kv in nomes)
                {
                    Texture t = null;
                    foreach (var n in kv.Value)
                    {
                        var caminho = n.StartsWith("K:") ? "PlanetaryBaseInc/BaseSystem/Icons/filter_" + n.Substring(2) : n.StartsWith("S:") ? "Squad/PartList/SimpleIcons/" + n.Substring(2) : n.Substring(2);
                        t = GameDatabase.Instance.GetTexture(caminho, false);
                        if (t != null) break;
                    }
                    cache[kv.Key] = t;
                }
            }
            return cache.TryGetValue(chave, out var r) ? r : null;
        }
    }

    /// <summary>Janela das obras (estilo do jogo).</summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class JanelaObras : MonoBehaviour
    {
        static JanelaObras inst;
        static Vessel nave; static Part oficina;
        Rect janela = new Rect(200, 90, 940, 660);
        bool aberta;
        Vector2 rolagemPecas, rolagemNos, rolagemFila, rolagemPlantas;
        string busca = "";
        bool todas;
        AvailablePart escolhida;
        int noOrigemIdx; float giro;
        List<AvailablePart> catalogo;
        Part destacada;
        int aba;   // 0 = nova obra, 1 = planta

        public static void Abrir(Vessel v, Part p) { nave = v; oficina = p; if (inst != null) inst.aberta = true; }
        public static void Fechar() { if (inst != null) { inst.aberta = false; inst.Destacar(null); } }

        void Awake() { inst = this; ConfigConstrucao.Carregar(); }
        void OnDestroy() { if (inst == this) inst = null; Destacar(null); icones.Limpar(); }

        static void Avisar(string erro) { if (erro != null) ScreenMessages.PostScreenMessage(erro, 3f); }

        public static double Custo(AvailablePart av)
        {
            var d = PartResourceLibrary.Instance.GetDefinition("RocketParts")?.density ?? 0.005;
            return av.partPrefab.mass / Math.Max(d, 1e-6);
        }

        static bool Liberada(AvailablePart av)
        {
            if (HighLogic.CurrentGame == null || HighLogic.CurrentGame.Mode != Game.Modes.CAREER && HighLogic.CurrentGame.Mode != Game.Modes.SCIENCE_SANDBOX) return true;
            return ResearchAndDevelopment.PartTechAvailable(av);
        }

        List<AvailablePart> Catalogo()
        {
            if (catalogo != null) return catalogo;
            catalogo = PartLoader.LoadedPartsList.Where(a => a.partPrefab != null && a.category != PartCategories.none && !a.TechHidden && Liberada(a))
                .OrderBy(a => a.title).ToList();
            return catalogo;
        }

        static bool DeBase(AvailablePart a)
        {
            var url = a.partUrl ?? "";
            return ConfigConstrucao.Pastas.Any(p => url.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        }

        void Destacar(Part p)
        {
            if (destacada == p) return;
            if (destacada != null) destacada.SetHighlightDefault();
            destacada = p;
            if (p != null) { p.SetHighlightColor(Color.cyan); p.SetHighlight(true, false); }
        }

        void OnGUI()
        {
            if (!aberta || nave == null) return;
            if (nave != FlightGlobals.ActiveVessel) { aberta = false; Destacar(null); return; }
            GUI.skin = HighLogic.Skin;
            janela = GUILayout.Window(GetInstanceID(), janela, Desenhar, "Obras da base — " + nave.vesselName);
        }

        void Desenhar(int id)
        {
            var m = nave.FindVesselModuleImplementing<OPMObras>();
            if (m == null) { GUILayout.Label("Sem módulo de obras."); GUI.DragWindow(); return; }
            double ritmo = m.Ritmo(out int kerbals);
            double rp = Recursos.Total(nave, "RocketParts"), spTem = Recursos.Total(nave, MetaisRaros.Componentes);
            GUILayout.Label($"Kerbals: {kerbals}  •  ritmo: {ritmo:F2} t/h  •  RocketParts: {rp:F0}  •  comp. avançados: {spTem:F0}  •  turno: {m.Modo()}" + (OPMObras.ComTAC && !m.Turnos ? (m.Dia() ? " (agora é dia)" : " (agora é noite)") : ""));
            if (!KISPonte.Disponivel) GUILayout.Label("<color=orange>KIS não encontrado: as obras não podem ser instaladas.</color>");
            if (OPMObras.ComTAC) PainelOPM.EscolherTurno(m);

            m.Alocar();
            GUILayout.Label("<b>Fila</b>" + (string.IsNullOrEmpty(m.Aviso) ? "" : "  —  " + m.Aviso) + $"  •  kerbals livres: {m.Livres}");
            rolagemFila = GUILayout.BeginScrollView(rolagemFila, GUILayout.Height(130));
            for (int i = 0; i < m.Fila.Count; i++)
            {
                var o = m.Fila[i];
                var av = PartLoader.getPartInfoByName(o.Peca);
                double falta = o.Falta();
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{i + 1}. {av?.title ?? o.Peca}{(o.DaPlanta ? " (planta)" : "")} — {100 * o.Feito / Math.Max(o.Custo, 1e-9):F0}% de {o.TextoCusto()}"
                    + (double.IsInfinity(falta) ? "" : $", ~{KSPUtil.PrintTimeCompact(falta, false)}") + (o.Estado.Length > 0 ? $" ({o.Estado})" : ""));
                if (GUILayout.Button("Prioridade " + Obra.NomesPrioridade[Mathf.Clamp(o.Prioridade, 0, 2)], GUILayout.Width(130))) { o.Prioridade = (o.Prioridade + 1) % 3; m.Alocar(); }
                if (GUILayout.Button("−", GUILayout.Width(24))) Avisar(m.PedirKerbal(o, -1));
                GUILayout.Label($"{o.Kerbals}/{OPMObras.Limite(o)}" + (o.Manual >= 0 ? "*" : ""), GUILayout.Width(40));
                if (GUILayout.Button("+", GUILayout.Width(24))) Avisar(m.PedirKerbal(o, +1));
                if (o.Manual >= 0 && GUILayout.Button("Auto", GUILayout.Width(44))) { o.Manual = -1; m.Alocar(); }
                if (GUILayout.Button(o.Pausada ? "Retomar" : "Parar", GUILayout.Width(70))) { o.Pausada = !o.Pausada; m.Alocar(); }
                if (GUILayout.Button("Cancelar", GUILayout.Width(80))) { m.Devolver(o); m.Fila.RemoveAt(i); if (o.DaPlanta) m.Planta = ""; break; }
                GUILayout.EndHorizontal();
            }
            if (m.Fila.Count == 0) GUILayout.Label("Nenhuma obra.");
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(aba == 0, "Nova obra", "Button")) aba = 0;
            if (GUILayout.Toggle(aba == 1, "Seguir planta", "Button")) aba = 1;
            GUILayout.EndHorizontal();
            if (aba == 0) NovaObra(m); else Plantas(m);

            if (GUILayout.Button("Fechar")) { aberta = false; Destacar(null); }
            GUI.DragWindow();
        }

        readonly IconesPecas icones = new IconesPecas();
        const float Tile = 84f; const int PorLinha = 6;
        int categoria = -1;   // -1 = peças de base, -2 = todas, senão PartCategories
        static readonly KeyValuePair<PartCategories, string>[] Categorias = {
            new KeyValuePair<PartCategories, string>(PartCategories.Pods, "Cápsulas"), new KeyValuePair<PartCategories, string>(PartCategories.FuelTank, "Tanques"),
            new KeyValuePair<PartCategories, string>(PartCategories.Engine, "Motores"), new KeyValuePair<PartCategories, string>(PartCategories.Control, "Controle"),
            new KeyValuePair<PartCategories, string>(PartCategories.Structural, "Estrutura"), new KeyValuePair<PartCategories, string>(PartCategories.Coupling, "Acoplamento"),
            new KeyValuePair<PartCategories, string>(PartCategories.Payload, "Carga"), new KeyValuePair<PartCategories, string>(PartCategories.Aero, "Aerodinâmica"),
            new KeyValuePair<PartCategories, string>(PartCategories.Ground, "Solo"), new KeyValuePair<PartCategories, string>(PartCategories.Thermal, "Térmico"),
            new KeyValuePair<PartCategories, string>(PartCategories.Electrical, "Elétrico"), new KeyValuePair<PartCategories, string>(PartCategories.Communication, "Comunicação"),
            new KeyValuePair<PartCategories, string>(PartCategories.Science, "Ciência"), new KeyValuePair<PartCategories, string>(PartCategories.Cargo, "Compartimentos"),
            new KeyValuePair<PartCategories, string>(PartCategories.Utility, "Utilitários"), new KeyValuePair<PartCategories, string>(PartCategories.Robotics, "Robótica"),
        };

        void BotaoCategoria(int id, string nome, string icone)
        {
            var tex = IconeCategoria.De(icone);
            var conteudo = tex != null ? new GUIContent(tex) : new GUIContent(nome.Substring(0, Math.Min(3, nome.Length)));
            var r = GUILayoutUtility.GetRect(38, 38, GUILayout.Width(38), GUILayout.Height(38));
            if (GUI.Toggle(r, categoria == id, conteudo, "Button")) { if (categoria != id) { categoria = id; rolagemPecas = Vector2.zero; } }
            if (r.Contains(Event.current.mousePosition)) dica = nome;
        }

        void NovaObra(OPMObras m)
        {
            GUILayout.BeginHorizontal();
            // categorias (como a coluna de filtros do VAB)
            // coluna de filtros como a do VAB: só ícones, nome ao passar o mouse
            GUILayout.BeginVertical(GUILayout.Width(44));
            BotaoCategoria(-1, "Peças de base", "base");
            BotaoCategoria(-2, "Todas", "all");
            foreach (var c in Categorias) BotaoCategoria((int)c.Key, c.Value, c.Key.ToString());
            GUILayout.EndVertical();

            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Buscar:", GUILayout.Width(55));
            busca = GUILayout.TextField(busca);
            GUILayout.EndHorizontal();
            var itens = Catalogo().Where(a => (categoria == -2 || (categoria == -1 ? DeBase(a) : (int)a.category == categoria))
                && (busca.Length == 0 || a.title.IndexOf(busca, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            int linhas = (itens.Count + PorLinha - 1) / PorLinha;
            float alturaVista = 360f, alturaLinha = Tile + 6;
            rolagemPecas = GUILayout.BeginScrollView(rolagemPecas, GUILayout.Height(alturaVista), GUILayout.Width(PorLinha * (Tile + 6) + 24));
            int primeira = Mathf.Max(0, (int)(rolagemPecas.y / alturaLinha) - 1);
            int ultima = Mathf.Min(linhas - 1, (int)((rolagemPecas.y + alturaVista) / alturaLinha) + 1);
            if (primeira > 0) GUILayout.Space(primeira * alturaLinha);
            var estiloNome = new GUIStyle(GUI.skin.label) { fontSize = 10, alignment = TextAnchor.UpperCenter, wordWrap = true, clipping = TextClipping.Clip };
            AvailablePart sobre = null;
            for (int l = primeira; l <= ultima && l < linhas; l++)
            {
                GUILayout.BeginHorizontal(GUILayout.Height(alturaLinha));
                for (int c = 0; c < PorLinha; c++)
                {
                    int i = l * PorLinha + c;
                    if (i >= itens.Count) { GUILayout.Space(Tile + 6); continue; }
                    var a = itens[i];
                    GUILayout.BeginVertical(GUILayout.Width(Tile + 2));
                    var r = GUILayoutUtility.GetRect(Tile, Tile, GUILayout.Width(Tile), GUILayout.Height(Tile));
                    bool emCima = r.Contains(Event.current.mousePosition);
                    if (emCima) sobre = a;
                    if (Event.current.type == EventType.Repaint)
                    {
                        if (emCima) GUI.Box(r, GUIContent.none);
                        GUI.DrawTexture(r, icones.Icone(a, emCima && sobreAnterior == a), ScaleMode.ScaleToFit, true);
                    }
                    if (Event.current.type == EventType.MouseUp && Event.current.button == 0 && emCima)
                    { Event.current.Use(); aberta = false; Destacar(null); ModoPosicionar.Iniciar(nave, a); }
                    if (emCima) dica = a.title;
                    GUILayout.EndVertical();
                }
                GUILayout.EndHorizontal();
            }
            if (ultima < linhas - 1) GUILayout.Space((linhas - 1 - ultima) * alturaLinha);
            GUILayout.EndScrollView();
            // nome ao passar o mouse, como a etiqueta do VAB
            if (!string.IsNullOrEmpty(dica) && Event.current.type == EventType.Repaint)
            {
                var est = new GUIStyle(GUI.skin.box) { fontSize = 12, wordWrap = false };
                var tam = est.CalcSize(new GUIContent(dica));
                GUI.Box(new Rect(Event.current.mousePosition.x + 14, Event.current.mousePosition.y + 16, tam.x + 8, tam.y + 2), dica, est);
            }
            if (Event.current.type == EventType.Repaint) dica = null;
            GUILayout.Label($"{itens.Count} peças. Clique numa peça e encaixe na base como no VAB.");
            GUILayout.EndVertical();

            // ficha da peça (como a informação do VAB ao passar o mouse)
            GUILayout.BeginVertical(GUILayout.Width(230));
            var f = sobreAnterior;
            if (f != null)
            {
                GUILayout.Label($"<b>{f.title}</b>");
                GUILayout.Label(f.manufacturer);
                var cf = new Obra { Custo = Custo(f), Avancado = MetaisRaros.ParteAvancada(f) };
                GUILayout.Label($"Massa: {f.partPrefab.mass:F2} t\nCusto: {cf.TextoCusto()}\nTripulação: {f.partPrefab.CrewCapacity}"
                    + (f.partPrefab.Resources.Count > 0 ? "\nRecursos: " + string.Join(", ", f.partPrefab.Resources.Cast<PartResource>().Select(x => x.info.displayName).Take(4)) : ""));
                var desc = f.description ?? "";
                GUILayout.Label(desc.Length > 420 ? desc.Substring(0, 420) + "…" : desc, new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true });
            }
            else GUILayout.Label("Passe o mouse numa peça para ver a ficha.");
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            if (Event.current.type == EventType.Repaint) sobreAnterior = sobre ?? sobreAnterior;
        }
        AvailablePart sobreAnterior;
        string dica;

        void Plantas(OPMObras m)
        {
            if (!string.IsNullOrEmpty(m.Planta))
            {
                GUILayout.Label("Seguindo: " + Path.GetFileNameWithoutExtension(m.Planta));
                if (GUILayout.Button("Parar de seguir")) { m.Planta = ""; m.Fila.RemoveAll(o => { if (o.DaPlanta) m.Devolver(o); return o.DaPlanta; }); }
                return;
            }
            GUILayout.Label("Naves salvas no VAB/SPH. A planta precisa começar pela mesma peça da base (ex.: o Hub central).");
            rolagemPlantas = GUILayout.BeginScrollView(rolagemPlantas, GUILayout.Height(170));
            foreach (var f in PlantaBase.Arquivos())
            {
                if (GUILayout.Button(Path.GetFileNameWithoutExtension(f) + "  (" + Path.GetFileName(Path.GetDirectoryName(f)) + ")"))
                {
                    m.Planta = f;
                    var r = PlantaBase.ProximaObra(m);
                    ScreenMessages.PostScreenMessage(r, 5f);
                }
            }
            GUILayout.EndScrollView();
        }
    }
}
