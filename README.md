# OPM-KSP Core

Gameplay features of **OPM-KSP (O Perfeito ModPack)** for Kerbal Space Program 1.12.x, without any graphics mods —
bring your own visuals (EVE, Scatterer, Parallax…). Not to be confused with *Outer Planets Mod* (OPM), which this pack uses.

> The in-game texts are mostly in Brazilian Portuguese for now.

## What it adds
- **Base construction queue** (Extraplanetary Launchpads + Kerbal Colonies): several works at once with priorities,
  kerbals split by priority or assigned by hand, scaffolds that merge, day/night/full-time shifts.
- **OPM panel** (toolbar button): works of every base, even on other planets, with cost and time per work, a crew
  simulator and the settings of every feature.
- **Rare metals**: rare metal ore in the ground (same drills as Metal Ore), refined rare metal and *advanced components*
  that high-tech parts need to be built on bases. Less ore on harder career difficulty (configurable on game creation).
- **Resource layers**: Metal Ore, rare metals and water (ice) on Kerbol/OPM bodies, each with its own color on the
  survey overlay and on the scanners.
- **Rare metal storage** containers for Planetary Base Systems.
- **Colonies life support** with TAC Life Support (optional), colonization tech tree tweaks.
- **Wormholes** between four star systems — Kerbol (with Outer Planets Mod), Kcalbeloh, Cosmic Serenity (Anubis) and
  Starpunk Cluster (Agaea) — and a **sky per star system**.
- **Mini-map** on flight (scanned bodies), IVA culling and other performance fixes.

## Install
With CKAN: install **OPM-KSP** (the whole modpack in one click: the four star systems, bases, colonies, parts and
tools) or only **OPM-KSP Core**. Graphics mods (EVE, Scatterer, Parallax, TUFX, Waterfall…) are listed as suggestions:
add the ones you like for the full experience, or play with the features alone.
Manual: copy `GameData/OPMIntegracoes` into your KSP `GameData` and install the dependencies listed below.

Required: Module Manager, Harmony 2, Kerbal Colonies, Extraplanetary Launchpads, Community Resource Pack.

## Build
`dotnet build -c Release Source/OPMColonias.csproj -p:KSPDir=<path to KSP>` (needs Kerbal Colonies and Harmony
installed in that KSP). The DLL is copied to `GameData/OPMIntegracoes/Plugins`.

## License
Code GPL-3.0; configs and textures CC BY-NC-SA 4.0. See `LICENSE.md`.

---

# OPM-KSP Core (português)

As funcionalidades do **OPM-KSP (O Perfeito ModPack)** para o KSP 1.12.x, sem mods gráficos: cada um escolhe o
visual que prefere. Fila de obras com prioridade, painel OPM, metal raro e componentes avançados, camadas de
recursos com cores, depósitos de metal raro, suporte à vida das colônias com o TAC (opcional), buracos de minhoca
entre os sistemas, céu por sistema, minimapa e otimizações.

Pelo CKAN: instale **OPM-KSP** (pacote completo com os quatro sistemas — Kerbol com o OPM, Kcalbeloh, Cosmic
Serenity e Starpunk Cluster — ligados por buracos de minhoca) ou só **OPM-KSP Core**. Os mods gráficos aparecem como
sugestões: com eles a experiência é completa; sem eles, fica a funcionalidade, focada em colônias interplanetárias do zero.
