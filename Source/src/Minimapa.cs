using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FinePrint;
using UnityEngine;
using static OPMColonias.Txt;

namespace OPMColonias
{
    /// <summary>
    /// OPM-KSP: minimapa. Um globo redondo do corpo celeste em que você está, no canto superior esquerdo do voo,
    /// iluminado pelo sol e centrado na nave. Aparece sozinho quando você entra na zona de influência de um corpo já
    /// escaneado (ou quando a varredura dele termina); o "X" fecha e o botão "Mapa" abre de novo. Corpo não escaneado:
    /// nada aparece, em qualquer modo de jogo (o planeta natal é sempre liberado).
    ///
    /// Arrastar gira (e solta a nave do centro), roda do mouse aproxima, clique escolhe um ponto: latitude, longitude,
    /// bioma, distância e "Marcar alvo", que cria um waypoint nativo do KSP e o ativa como alvo de navegação (HUD/navball).
    ///
    /// O globo é desenhado pela CPU numa textura de 220 px (amostragem bilinear) a partir de uma cópia (resolução original, até 4096 px)
    /// da textura que o próprio planeta usa no
    /// espaço (OPM, Kcalbeloh e qualquer Kopernicus), no máximo uma vez por segundo. Sem câmera nem objeto na cena.
    ///
    /// Escaneado = varredura completa do Surveying Scanner (M700), a mesma marcação nativa do mapa de recursos.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class Minimapa : MonoBehaviour
    {
        static int Tam => quadrado ? 300 : 220;    // lado do globo, em pixels (redondo: 220; quadrado: 300)
        const string Trava = "OPM_Minimapa";
        static readonly string ArqConfig = KSPUtil.ApplicationRootPath + "GameData/OPMIntegracoes/PluginData/Minimapa.cfg";

        // Mapas copiados por planeta (sobrevivem à troca de cena: a cópia custa ~0,1 s)
        static readonly Dictionary<string, Mapa> cacheCor = new Dictionary<string, Mapa>();
        static readonly Dictionary<string, Mapa> cacheBioma = new Dictionary<string, Mapa>();

        // Preferências
        static bool carregouPrefs, grade = true, biomas;
        static bool quadrado;                      // estilo: false = redondo (padrão), true = quadrado com painel de fundo
        static string modoExigir = "true";         // true: exige escaneamento em qualquer modo (padrão); false: livre

        bool aberto, uiVisivel = true, disponivel;
        CelestialBody corpo;
        double lat0, lon0;                         // centro da vista, em graus
        float zoom = 1f;
        bool seguir = true;
        float proxRender, proxChecagem;
        Texture2D tela;
        Color32[] buf;
        bool sujo = true;
        int versaoVista; static int versaoPrefs;
        string aviso;

        // Interação
        bool arrastando, moveu;
        Vector2 inicioArraste;
        bool temSel;
        double selLat, selLon;

        class Mapa { public int w, h; public Color32[] px; public Texture origem; public int larguraOrigem; public float quando; public bool refeito; }

        float Esc => GameSettings.UI_SCALE;
        Rect AreaGlobo => quadrado ? new Rect(18, 72 * Esc + 8, Tam, Tam) : new Rect(10, 72 * Esc, Tam, Tam);
        Rect AreaTotal => quadrado
            ? new Rect(10, 72 * Esc, Tam + 16, Tam + (temSel ? 140 : 46))
            : new Rect(6, 72 * Esc - 4, Tam + 8, Tam + (temSel ? 128 : 40));

        // ------------------------------------------------------------------ ciclo de vida

        void Start()
        {
            CarregarPrefs();
            GameEvents.onHideUI.Add(EsconderUI);
            GameEvents.onShowUI.Add(MostrarUI);
        }

        void OnDestroy()
        {
            GameEvents.onHideUI.Remove(EsconderUI);
            GameEvents.onShowUI.Remove(MostrarUI);
            InputLockManager.RemoveControlLock(Trava);
            if (tela != null) Destroy(tela);
        }

        void EsconderUI() => uiVisivel = false;
        void MostrarUI() => uiVisivel = true;

        void Update()
        {
            var c = FlightGlobals.currentMainBody;
            if (c != corpo)
            {
                // Entrou na zona de influência de outro corpo: abre sozinho se ele já foi escaneado.
                corpo = c; temSel = false; zoom = 1f; seguir = true; sujo = true;
                disponivel = Liberado(c);
                aberto = disponivel;
                proxRender = 0;
            }
            else if (Time.unscaledTime >= proxChecagem)
            {
                proxChecagem = Time.unscaledTime + 1f;
                bool d = Liberado(corpo);
                if (d && !disponivel)
                {
                    aberto = true; sujo = true;
                    ScreenMessages.PostScreenMessage(Tx("MapaDisponivel", corpo.displayName.LocalizeRemoveGender()), 5f, ScreenMessageStyle.UPPER_CENTER);
                }
                disponivel = d;
            }

            // Centrado na nave e com a luz do sol atualizada, no máximo uma vez por segundo.
            var v = FlightGlobals.ActiveVessel;
            if (aberto && disponivel && seguir && v != null && v.mainBody == corpo && Time.unscaledTime >= proxRender)
            {
                proxRender = Time.unscaledTime + 1f;
                lat0 = v.latitude; lon0 = Normalizar(v.longitude); sujo = true;
            }

            // Com o mouse sobre o minimapa, a roda e os cliques não chegam à câmera do jogo.
            bool sobre = aberto && disponivel && uiVisivel && AreaTotal.Contains(new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y));
            if (sobre) InputLockManager.SetControlLock(ControlTypes.CAMERACONTROLS | ControlTypes.MAP_UI, Trava);
            else InputLockManager.RemoveControlLock(Trava);
        }

        // ------------------------------------------------------------------ interface

        void OnGUI()
        {
            if (!uiVisivel || corpo == null || !disponivel) return;
            GUI.skin = HighLogic.Skin;
            var area = AreaGlobo;

            if (!aberto)
            {
                if (GUI.Button(new Rect(area.x, area.y, 70, 26), Tx("Mapa"))) { aberto = true; seguir = true; proxRender = 0; }
                return;
            }

            if (quadrado) GUI.Box(AreaTotal, "");
            if (versaoVista != versaoPrefs) { versaoVista = versaoPrefs; sujo = true; }
            if (sujo) Renderizar();
            if (tela != null) GUI.DrawTexture(area, tela);
            var titulo = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontSize = 12, fontStyle = FontStyle.Bold };
            GUI.Label(new Rect(area.x, area.y + 4, Tam, 20), corpo.displayName.LocalizeRemoveGender(), titulo);
            if (aviso != null) GUI.Label(new Rect(area.x, area.yMax - 22, Tam, 20), aviso, new GUIStyle(titulo) { fontSize = 10, fontStyle = FontStyle.Normal });
            Marcadores(area);

            // Cantos do globo: estilo e fechar. Desenhados ANTES de tratar o mouse do globo, senão o clique
            // vai para o globo (no estilo quadrado os cantos ficam dentro da área dele) e os botões nunca respondem.
            if (GUI.Button(BotaoEstilo(area), quadrado ? "( )" : "[ ]"))
            {
                quadrado = !quadrado; sujo = true; temSel = false; arrastando = false; SalvarPrefs();
                return;                                   // a área mudou de tamanho: redesenha no próximo quadro
            }
            if (GUI.Button(BotaoFechar(area), "X")) { aberto = false; temSel = false; arrastando = false; return; }

            Interagir(area);

            // Barra de controles
            float y = area.yMax + 4, x = area.x;
            var b = GUI.skin.button;
            bool s = GUI.Toggle(new Rect(x, y, 44, 24), seguir, Tx("Nave"), b); x += 46;
            if (s != seguir) { seguir = s; proxRender = 0; }
            if (GUI.Button(new Rect(x, y, 24, 24), "+")) { zoom = Mathf.Min(zoom * 1.5f, 16f); sujo = true; } x += 26;
            if (GUI.Button(new Rect(x, y, 24, 24), "-")) { zoom = Mathf.Max(zoom / 1.5f, 1f); sujo = true; } x += 26;
            bool g = GUI.Toggle(new Rect(x, y, 48, 24), grade, Tx("Grade"), b); x += 50;
            bool bi = GUI.Toggle(new Rect(x, y, 48, 24), biomas, Tx("Bioma"), b); x += 50;
            if (g != grade || bi != biomas) { grade = g; biomas = bi; sujo = true; SalvarPrefs(); }
            // Ponto escolhido
            if (temSel)
            {
                var caixa = new Rect(area.x, y + 28, Tam, 92);
                GUI.Box(caixa, "");
                var info = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = false };
                GUI.Label(new Rect(caixa.x + 6, caixa.y + 2, Tam - 12, 18), $"{Grau(selLat, "N", "S")}   {Grau(selLon, Tx("Leste"), Tx("Oeste"))}", info);
                GUI.Label(new Rect(caixa.x + 6, caixa.y + 18, Tam - 12, 18), Tx("BiomaX", NomeBioma(corpo, selLat, selLon)), info);
                var v = FlightGlobals.ActiveVessel;
                if (v != null && v.mainBody == corpo)
                    GUI.Label(new Rect(caixa.x + 6, caixa.y + 34, Tam - 12, 18), Tx("Distancia", $"{DistanciaKm(corpo, v.latitude, v.longitude, selLat, selLon):N1}"), info);
                if (GUI.Button(new Rect(caixa.x + 6, caixa.y + 60, 110, 26), Tx("MarcarAlvo"))) MarcarAlvo();
                if (AlvosOpm().Any() && GUI.Button(new Rect(caixa.x + 120, caixa.y + 60, 94, 26), Tx("LimparAlvos")))
                    foreach (var wp in AlvosOpm().ToList()) ScenarioCustomWaypoints.RemoveWaypoint(wp);
            }
        }

        static Rect BotaoEstilo(Rect area) => new Rect(area.x, area.y, 30, 22);
        static Rect BotaoFechar(Rect area) => new Rect(area.xMax - 24, area.y, 24, 22);

        // ------------------------------------------------------------------ mouse

        void Interagir(Rect area)
        {
            var ev = Event.current;
            var rel = ev.mousePosition - area.position;
            double meio = Tam * 0.5;
            bool dentro = quadrado
                ? rel.x >= 0 && rel.y >= 0 && rel.x <= Tam && rel.y <= Tam
                : (rel.x - meio) * (rel.x - meio) + (rel.y - meio) * (rel.y - meio) <= meio * meio;
            if (BotaoEstilo(area).Contains(ev.mousePosition) || BotaoFechar(area).Contains(ev.mousePosition)) dentro = false;
            switch (ev.type)
            {
                case EventType.MouseDown when dentro && ev.button == 0:
                    arrastando = true; moveu = false; inicioArraste = ev.mousePosition; ev.Use(); break;
                case EventType.MouseDrag when arrastando:
                    if ((ev.mousePosition - inicioArraste).sqrMagnitude > 16) { moveu = true; seguir = false; }
                    if (moveu)
                    {
                        double grauPorPx = Mathf.Rad2Deg / (meio * zoom);
                        lon0 = Normalizar(lon0 - ev.delta.x * grauPorPx / Math.Max(Math.Cos(lat0 * Mathf.Deg2Rad), 0.35));
                        lat0 = Math.Max(-90, Math.Min(90, lat0 + ev.delta.y * grauPorPx));
                        sujo = true;
                    }
                    ev.Use(); break;
                case EventType.MouseUp when arrastando:
                    arrastando = false;
                    if (!moveu && dentro && PixelParaLatLon(rel, out selLat, out selLon)) temSel = true;
                    ev.Use(); break;
                case EventType.ScrollWheel when dentro:
                    zoom = Mathf.Clamp(zoom * (ev.delta.y > 0 ? 1 / 1.15f : 1.15f), 1f, 16f);
                    sujo = true; ev.Use(); break;
            }
        }

        // ------------------------------------------------------------------ projeção (ortográfica)
        // Ponto do planeta (lat, lon) → vetor p = (cos lat·sen lon, sen lat, cos lat·cos lon).
        // Vista: v = Rx(lat0)·Ry(−lon0)·p — o centro da vista fica em (0,0,1), virado para quem olha.

        bool PixelParaLatLon(Vector2 pixelGui, out double lat, out double lon)
        {
            double meio = Tam * 0.5;
            double x = (pixelGui.x - meio) / meio / zoom;
            double y = (meio - pixelGui.y) / meio / zoom;
            lat = lon = 0;
            double r2 = x * x + y * y;
            if (r2 > 1) return false;
            VistaParaCorpo(x, y, Math.Sqrt(1 - r2), out lat, out lon);
            return true;
        }

        void VistaParaCorpo(double x, double y, double z, out double lat, out double lon)
        {
            double b = lat0 * Mathf.Deg2Rad, a = lon0 * Mathf.Deg2Rad;
            double y1 = y * Math.Cos(b) + z * Math.Sin(b);
            double z1 = -y * Math.Sin(b) + z * Math.Cos(b);
            double x2 = x * Math.Cos(a) + z1 * Math.Sin(a);
            double z2 = -x * Math.Sin(a) + z1 * Math.Cos(a);
            lat = Math.Asin(Math.Max(-1, Math.Min(1, y1))) * Mathf.Rad2Deg;
            lon = Math.Atan2(x2, z2) * Mathf.Rad2Deg;
        }

        /// <summary>Posição na área do globo (coordenadas de GUI) ou false se o ponto está do outro lado.</summary>
        bool LatLonParaPixel(double lat, double lon, out Vector2 px)
        {
            double fi = lat * Mathf.Deg2Rad, la = lon * Mathf.Deg2Rad;
            double x = Math.Cos(fi) * Math.Sin(la), y = Math.Sin(fi), z = Math.Cos(fi) * Math.Cos(la);
            double a = -lon0 * Mathf.Deg2Rad, b = lat0 * Mathf.Deg2Rad;
            double x1 = x * Math.Cos(a) + z * Math.Sin(a);
            double z1 = -x * Math.Sin(a) + z * Math.Cos(a);
            double y2 = y * Math.Cos(b) - z1 * Math.Sin(b);
            double z2 = y * Math.Sin(b) + z1 * Math.Cos(b);
            double meio = Tam * 0.5;
            px = new Vector2((float)(meio + x1 * zoom * meio), (float)(meio - y2 * zoom * meio));
            return z2 > 0 && px.x >= 0 && px.y >= 0 && px.x <= Tam && px.y <= Tam;
        }

        // ------------------------------------------------------------------ desenho do globo

        void Renderizar()
        {
            sujo = false;
            if (tela != null && tela.width != Tam) { Destroy(tela); tela = null; }
            if (tela == null) { tela = new Texture2D(Tam, Tam, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp }; buf = new Color32[Tam * Tam]; }

            Mapa mapa = biomas ? MapaBiomas(corpo) : (MapaCor(corpo) ?? MapaBiomas(corpo));
            aviso = mapa == null ? Tx("SemTextura") : (!biomas && !cacheCor.ContainsKey(corpo.name) ? Tx("SemTextura2") : null);

            // Direção do sol (a estrela que este corpo orbita) no mesmo sistema de coordenadas do globo
            bool temSol = false; double sx = 0, sy = 0, sz = 0;
            var estrela = corpo;
            while (estrela != null && !estrela.isStar && estrela.referenceBody != null && estrela.referenceBody != estrela) estrela = estrela.referenceBody;
            if (estrela != null && estrela != corpo && estrela.isStar)
            {
                double sl = corpo.GetLatitude(estrela.position) * Mathf.Deg2Rad, so = corpo.GetLongitude(estrela.position) * Mathf.Deg2Rad;
                sx = Math.Cos(sl) * Math.Sin(so); sy = Math.Sin(sl); sz = Math.Cos(sl) * Math.Cos(so);
                temSol = true;
            }

            double meio = Tam * 0.5;
            double b = lat0 * Mathf.Deg2Rad, a = lon0 * Mathf.Deg2Rad;
            double cb = Math.Cos(b), sb = Math.Sin(b), ca = Math.Cos(a), sa = Math.Sin(a);
            double passoGrade = 30, larguraGrade = 0.5 / zoom;
            var transparente = new Color32(0, 0, 0, 0);
            var borda = new Color32(15, 15, 20, 230);
            var espaco = new Color32(5, 6, 12, 200);
            double rLente = meio * meio, rBorda = (meio - 2) * (meio - 2);

            for (int j = 0; j < Tam; j++)
            {
                double dy = j + 0.5 - meio;
                double y = dy / meio / zoom;           // linha 0 da textura = embaixo
                for (int i = 0; i < Tam; i++)
                {
                    int k = j * Tam + i;
                    double dx = i + 0.5 - meio;
                    double d2 = dx * dx + dy * dy;
                    if (!quadrado && d2 > rLente) { buf[k] = transparente; continue; }   // minimapa redondo
                    if (!quadrado && d2 > rBorda) { buf[k] = borda; continue; }
                    double x = dx / meio / zoom;
                    double r2 = x * x + y * y;
                    if (r2 > 1) { buf[k] = quadrado ? transparente : espaco; continue; }
                    double z = Math.Sqrt(1 - r2);
                    double y1 = y * cb + z * sb, z1 = -y * sb + z * cb;
                    double x2 = x * ca + z1 * sa, z2 = -x * sa + z1 * ca;
                    double lat = Math.Asin(y1 > 1 ? 1 : y1 < -1 ? -1 : y1) * Mathf.Rad2Deg;
                    double lon = Math.Atan2(x2, z2) * Mathf.Rad2Deg;

                    Color32 c = mapa != null ? Amostrar(mapa, lat, lon) : new Color32(60, 60, 70, 255);
                    // volume: borda mais escura; dia/noite pela posição do sol (a noite fica visível, só mais escura)
                    double luz = 0.8 + 0.2 * z;
                    if (temSol)
                    {
                        double dot = x2 * sx + y1 * sy + z2 * sz;
                        double t = Math.Max(0, Math.Min(1, (dot + 0.08) / 0.3));
                        luz *= 0.3 + 0.7 * t * t * (3 - 2 * t);
                    }
                    c.r = (byte)(c.r * luz); c.g = (byte)(c.g * luz); c.b = (byte)(c.b * luz); c.a = 255;
                    if (grade && (PertoDe(lat, passoGrade, larguraGrade) || (Math.Abs(lat) < 85 && PertoDe(lon, passoGrade, larguraGrade / Math.Max(Math.Cos(lat * Mathf.Deg2Rad), 0.1)))))
                    {
                        c.r = (byte)((c.r + 255) / 2); c.g = (byte)((c.g + 255) / 2); c.b = (byte)((c.b + 255) / 2);
                    }
                    buf[k] = c;
                }
            }
            tela.SetPixels32(buf);
            tela.Apply(false);
        }

        static bool PertoDe(double grau, double passo, double largura)
        {
            double r = Math.Abs(grau % passo);
            return r < largura || passo - r < largura;
        }

        /// <summary>Mesma convenção de textura do KSP (CBAttributeMapSO): longitude 90° na borda, latitude −90° embaixo.</summary>
        /// <summary>Amostra bilinear (mistura os 4 pixels vizinhos): sem "quadradinhos" ao aproximar.</summary>
        static Color32 Amostrar(Mapa m, double lat, double lon)
        {
            double u = 1 - ((((lon - 90) % 360) + 360) % 360) / 360.0;
            double v = (lat + 90) / 180.0;
            double fx = u * m.w - 0.5, fy = v * m.h - 0.5;
            int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
            double tx = fx - x0, ty = fy - y0;
            int x1 = x0 + 1, y1 = y0 + 1;
            x0 = ((x0 % m.w) + m.w) % m.w; x1 = ((x1 % m.w) + m.w) % m.w;          // longitude dá a volta
            if (y0 < 0) y0 = 0; if (y1 >= m.h) y1 = m.h - 1; if (y0 >= m.h) y0 = m.h - 1; if (y1 < 0) y1 = 0;
            var a = m.px[y0 * m.w + x0]; var b = m.px[y0 * m.w + x1];
            var c = m.px[y1 * m.w + x0]; var d = m.px[y1 * m.w + x1];
            double w00 = (1 - tx) * (1 - ty), w10 = tx * (1 - ty), w01 = (1 - tx) * ty, w11 = tx * ty;
            return new Color32(
                (byte)(a.r * w00 + b.r * w10 + c.r * w01 + d.r * w11),
                (byte)(a.g * w00 + b.g * w10 + c.g * w01 + d.g * w11),
                (byte)(a.b * w00 + b.b * w10 + c.b * w01 + d.b * w11), 255);
        }


        // ------------------------------------------------------------------ marcadores

        static Texture2D pixelBranco;

        void Marcadores(Rect area)
        {
            if (pixelBranco == null) { pixelBranco = new Texture2D(1, 1); pixelBranco.SetPixel(0, 0, Color.white); pixelBranco.Apply(); }
            var corAntes = GUI.color;
            var estilo = new GUIStyle(GUI.skin.label) { fontSize = 11, normal = { textColor = Color.yellow } };

            // Waypoints do planeta (contratos e personalizados)
            var nav = NavWaypoint.fetch;
            foreach (var wp in WaypointsDoCorpo())
            {
                if (!LatLonParaPixel(wp.latitude, wp.longitude, out var p)) continue;
                bool ativo = nav != null && nav.IsActive && nav.IsUsing(wp);
                Ponto(area, p, ativo ? Color.magenta : Color.yellow, ativo ? 9 : 7);
                GUI.Label(new Rect(area.x + p.x + 6, area.y + p.y - 9, 140, 18), wp.name, estilo);
            }

            // Ponto selecionado
            if (temSel && LatLonParaPixel(selLat, selLon, out var s))
            {
                Ponto(area, s, Color.red, 3);
                GUI.color = Color.red;
                GUI.DrawTexture(new Rect(area.x + s.x - 8, area.y + s.y - 1, 17, 2), pixelBranco);
                GUI.DrawTexture(new Rect(area.x + s.x - 1, area.y + s.y - 8, 2, 17), pixelBranco);
            }

            // Nave ativa
            var v = FlightGlobals.ActiveVessel;
            if (v != null && v.mainBody == corpo && LatLonParaPixel(v.latitude, v.longitude, out var n))
            {
                Ponto(area, n, Color.black, 11);
                Ponto(area, n, Color.green, 7);
            }
            GUI.color = corAntes;
        }

        static void Ponto(Rect area, Vector2 p, Color cor, float tam)
        {
            GUI.color = cor;
            GUI.DrawTexture(new Rect(area.x + p.x - tam / 2, area.y + p.y - tam / 2, tam, tam), pixelBranco);
        }

        IEnumerable<Waypoint> WaypointsDoCorpo()
        {
            var lista = WaypointManager.Instance()?.Waypoints;
            if (lista == null) return Enumerable.Empty<Waypoint>();
            return lista.Where(w => w != null && w.celestialName == corpo.name && w.isOnSurface);
        }

        IEnumerable<Waypoint> AlvosOpm() => WaypointsDoCorpo().Where(w => w.isCustom && w.name != null && (w.name.StartsWith("Alvo ") || w.name.StartsWith("Target ") || w.name.StartsWith(Tx("Alvo") + " ")));   // saves podem ter sido marcados em outro idioma

        // ------------------------------------------------------------------ alvo (waypoint nativo)

        void MarcarAlvo()
        {
            int n = 1;
            var nomes = new HashSet<string>((WaypointManager.Instance()?.Waypoints ?? new List<Waypoint>()).Select(w => w.name));
            while (nomes.Contains(Tx("Alvo") + " " + n)) n++;

            double alt = 0;
            try { alt = Math.Max(0, corpo.TerrainAltitude(selLat, selLon, true)); } catch { }

            var wp = new Waypoint
            {
                name = Tx("Alvo") + " " + n,
                celestialName = corpo.name,
                latitude = selLat,
                longitude = selLon,
                altitude = alt,
            };
            ScenarioCustomWaypoints.AddWaypoint(wp);

            var nav = NavWaypoint.fetch;
            if (nav != null)
            {
                if (nav.IsActive) { nav.Clear(); nav.Deactivate(); }
                nav.Setup(wp);
                nav.Activate();
            }
            ScreenMessages.PostScreenMessage(Tx("AlvoMarcado", wp.name, corpo.displayName.LocalizeRemoveGender()), 4f, ScreenMessageStyle.UPPER_CENTER);
            temSel = false;
        }

        // ------------------------------------------------------------------ regras e dados

        bool Liberado(CelestialBody c)
        {
            if (c == null) return false;
            if (modoExigir == "false") return true;                     // só se desligado no OPMColonias.cfg
            if (c == FlightGlobals.GetHomeBody()) return true;           // o planeta natal já é conhecido desde o início
            var rm = ResourceMap.Instance;
            return rm != null && rm.IsPlanetScanned(c.flightGlobalsIndex);
        }

        static string NomeBioma(CelestialBody c, double lat, double lon)
        {
            try
            {
                var att = c.BiomeMap?.GetAtt(lat * Mathf.Deg2Rad, lon * Mathf.Deg2Rad);
                if (att == null) return "—";
                return string.IsNullOrEmpty(att.displayname) ? att.name : att.displayname.LocalizeRemoveGender();
            }
            catch { return "—"; }
        }

        static double DistanciaKm(CelestialBody c, double la1, double lo1, double la2, double lo2)
        {
            double f1 = la1 * Mathf.Deg2Rad, f2 = la2 * Mathf.Deg2Rad, dl = (lo2 - lo1) * Mathf.Deg2Rad;
            double cosc = Math.Sin(f1) * Math.Sin(f2) + Math.Cos(f1) * Math.Cos(f2) * Math.Cos(dl);
            return Math.Acos(Math.Max(-1, Math.Min(1, cosc))) * c.Radius / 1000.0;
        }

        static string Grau(double v, string pos, string neg) => $"{Math.Abs(v):F2}° {(v >= 0 ? pos : neg)}";
        static double Normalizar(double lon) { lon %= 360; if (lon > 180) lon -= 360; if (lon < -180) lon += 360; return lon; }

        /// <summary>Cópia legível da textura que o planeta usa no espaço (ScaledSpace).</summary>
        static Mapa MapaCor(CelestialBody c)
        {
            if (cacheCor.TryGetValue(c.name, out var m))
            {
                // No Windows o Kopernicus/KSPTextureLoader carregam a textura do planeta aos poucos (ou trocam o objeto
                // quando termina): uma cópia feita cedo fica "meio desenhada". Refaz se a textura mudou e uma vez ~15 s depois.
                var atual = TexturaEspaco(c);
                bool mudou = atual != null && (atual != m.origem || atual.width != m.larguraOrigem);
                bool revisar = !m.refeito && Time.realtimeSinceStartup - m.quando > 15f;
                if (!mudou && !revisar) return m;
                cacheCor.Remove(c.name);
                var novo = MapaCor(c);
                if (novo == null) { cacheCor[c.name] = m; m.refeito = true; return m; }
                novo.refeito = true;
                return novo;
            }
            try
            {
                var tex = TexturaEspaco(c);
                if (tex == null)
                {
                    // Kopernicus descarrega texturas de planetas fora de vista: pede para carregar e tenta de novo.
                    var sob = c.scaledBody?.GetComponents<Component>().FirstOrDefault(x => x != null && x.GetType().Name == "ScaledSpaceOnDemand");
                    sob?.GetType().GetMethod("LoadTextures", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(sob, null);
                    tex = TexturaEspaco(c);
                }
                if (tex == null) return null;

                // sempre a resolução original (até 4096 px): no Windows, reduzir deixava o mapa feio e o ganho era pequeno
                int w = Mathf.Min(4096, Mathf.Max(1024, tex.width)) & ~1, h = w / 2;
                // só o planeta atual fica na memória (a cópia de 4096 px ocupa ~32 MB de RAM)
                cacheCor.Clear();
                var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(tex, rt);
                var antes = RenderTexture.active;
                RenderTexture.active = rt;
                var leitura = new Texture2D(w, h, TextureFormat.RGBA32, false);
                leitura.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                RenderTexture.active = antes;
                RenderTexture.ReleaseTemporary(rt);
                m = new Mapa { w = w, h = h, px = leitura.GetPixels32(), origem = tex, larguraOrigem = tex.width, quando = Time.realtimeSinceStartup };
                Destroy(leitura);
                cacheCor[c.name] = m;
                return m;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[OPM-KSP] Minimapa: textura de {c.name} indisponível: {e.Message}");
                return null;
            }
        }

        static Texture TexturaEspaco(CelestialBody c)
        {
            var r = c.scaledBody?.GetComponent<MeshRenderer>();
            var mat = r?.sharedMaterial;
            if (mat == null || !mat.HasProperty("_MainTex")) return null;
            var t = mat.GetTexture("_MainTex");
            return t != null && t.width >= 64 ? t : null;
        }

        /// <summary>Mapa de biomas na mesma convenção de textura (gerado uma vez por planeta).</summary>
        static Mapa MapaBiomas(CelestialBody c)
        {
            if (cacheBioma.TryGetValue(c.name, out var m)) return m;
            var bm = c.BiomeMap;
            if (bm == null) return null;
            const int w = 512, h = 256;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                double lat = ((y + 0.5) / h * 180 - 90) * Mathf.Deg2Rad;
                for (int x = 0; x < w; x++)
                {
                    double u = (x + 0.5) / w;
                    double lon = (90 + (1 - u) * 360) * Mathf.Deg2Rad;
                    var att = bm.GetAtt(lat, lon);
                    px[y * w + x] = att != null ? (Color32)att.mapColor : new Color32(40, 40, 40, 255);
                }
            }
            m = new Mapa { w = w, h = h, px = px };
            cacheBioma[c.name] = m;
            return m;
        }

        // ------------------------------------------------------------------ preferências

        // acesso do painel OPM
        public static bool Grade { get { CarregarPrefs(); return grade; } set { CarregarPrefs(); grade = value; SalvarPrefs(); versaoPrefs++; } }
        public static bool Biomas { get { CarregarPrefs(); return biomas; } set { CarregarPrefs(); biomas = value; SalvarPrefs(); versaoPrefs++; } }
        public static bool Quadrado { get { CarregarPrefs(); return quadrado; } set { CarregarPrefs(); quadrado = value; SalvarPrefs(); versaoPrefs++; } }
        public static bool ExigirEscaneamento { get { CarregarPrefs(); return modoExigir != "false"; } set { CarregarPrefs(); modoExigir = value ? "true" : "false"; versaoPrefs++; } }

        static void CarregarPrefs()
        {
            if (carregouPrefs) return;
            carregouPrefs = true;
            // OPMColonias.cfg: exigirEscaneamento = true (padrão, inclusive no sandbox) | false
            modoExigir = (GameDatabase.Instance?.GetConfigNodes("OPM_MINIMAPA").FirstOrDefault()?.GetValue("exigirEscaneamento") ?? "true").Trim().ToLowerInvariant();

            var no = System.IO.File.Exists(ArqConfig) ? ConfigNode.Load(ArqConfig)?.GetNode("MINIMAPA") : null;
            if (no == null) return;
            bool.TryParse(no.GetValue("grade") ?? "true", out grade);
            bool.TryParse(no.GetValue("biomas") ?? "false", out biomas);
            bool.TryParse(no.GetValue("quadrado") ?? "false", out quadrado);
        }

        static void SalvarPrefs()
        {
            try
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ArqConfig));
                var raiz = new ConfigNode();
                var no = raiz.AddNode("MINIMAPA");
                no.AddValue("grade", grade);
                no.AddValue("biomas", biomas);
                no.AddValue("quadrado", quadrado);
                raiz.Save(ArqConfig);
            }
            catch (Exception e) { Debug.LogWarning("[OPM-KSP] Minimapa: não salvou preferências: " + e.Message); }
        }
    }
}
