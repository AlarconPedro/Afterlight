![Afterlight: Out of the Cradle](imagens/afterlight-banner.png)

# Afterlight: Out of the Cradle

*"A planet is the cradle of mind, but one cannot live in a cradle forever."* — Konstantin Tsiolkovsky

Leave the cradle. Cross the darkness of a black hole. Be guided by Anubis through the realm of dead stars, and start
again on a new Gaia. **Afterlight** is a gameplay modpack for Kerbal Space Program 1.12.x about building interplanetary
colonies from nothing, across four star systems linked by wormholes: Kerbol (with Outer Planets Mod), Kcalbeloh,
Cosmic Serenity (Anubis) and Starpunk Cluster (Agaea).

It brings **no graphics mods**: bring your own visuals (EVE, Scatterer, Parallax…) for the full experience, or play
with the features alone.

> The in-game texts are mostly in Brazilian Portuguese for now.

[![Sponsor](https://img.shields.io/badge/Sponsor-Afterlight-ea4aaa?logo=githubsponsors)](https://github.com/sponsors/AlarconPedro)
Afterlight is free, and every feature stays free. If you enjoy the journey, you can
[support it on GitHub Sponsors](https://github.com/sponsors/AlarconPedro).

## What it adds
- **Base construction queue** (Extraplanetary Launchpads + Kerbal Colonies): several works at once with priorities,
  kerbals split by priority or assigned by hand, scaffolds that merge, day/night/full-time shifts.
- **Colony panel** (toolbar button): works of every base, even on other planets, with cost and time per work, a crew
  simulator and the settings of every feature.
- **Rare metals**: rare metal ore in the ground (same drills as Metal Ore), refined rare metal and *advanced components*
  that high-tech parts need to be built on bases. Less ore on harder career difficulty (configurable on game creation).
- **Resource layers**: Metal Ore, rare metals and water (ice) on Kerbol/OPM bodies, each with its own color on the
  survey overlay and on the scanners.
- **Rare metal storage** containers for Planetary Base Systems.
- **Colony life support** with TAC Life Support (optional), colonization tech tree tweaks.
- **Wormholes** between four star systems — Kerbol (with Outer Planets Mod), Kcalbeloh, Cosmic Serenity (Anubis) and
  Starpunk Cluster (Agaea) — and a **sky per star system**.
- **Mini-map** on flight (scanned bodies), IVA culling and other performance fixes.

## Install
With CKAN: install **Afterlight** (the whole modpack in one click: the four star systems, bases, colonies, parts and
tools) or only **Afterlight-Core** (the features, if you pick the other mods yourself). Graphics mods (EVE, Scatterer, Parallax, TUFX, Waterfall…) are listed as suggestions:
add the ones you like for the full experience, or play with the features alone.
Manual: copy `GameData/OPMIntegracoes` into your KSP `GameData` and install the dependencies listed below.

Required: Module Manager, Harmony 2, Kerbal Colonies, Extraplanetary Launchpads, Community Resource Pack.

## Build
`dotnet build -c Release Source/OPMColonias.csproj -p:KSPDir=<path to KSP>` (needs Kerbal Colonies and Harmony
installed in that KSP). The DLL is copied to `GameData/OPMIntegracoes/Plugins`.

## License
Code GPL-3.0; configs and textures CC BY-NC-SA 4.0. See `LICENSE.md`.

---

# Afterlight: Out of the Cradle (português)

Deixe o berço. Atravesse a escuridão de um buraco negro. Seja guiado por Anubis pelo reino das estrelas mortas e
recomece numa nova Gaia. O **Afterlight** é um modpack de jogabilidade para o KSP 1.12.x sobre construir colônias
interplanetárias do zero, em quatro sistemas estelares ligados por buracos de minhoca: Kerbol (com o Outer Planets
Mod), Kcalbeloh, Cosmic Serenity (Anubis) e Starpunk Cluster (Agaea).

Traz fila de obras com prioridade, painel das colônias, metal raro e componentes avançados, camadas de recursos com
cores, depósitos de metal raro, suporte à vida das colônias com o TAC (opcional), buracos de minhoca, céu por sistema,
minimapa e otimizações. **Não traz mods gráficos**: com eles a experiência é completa; sem eles, fica a funcionalidade.

Pelo CKAN: instale **Afterlight** (pacote completo) ou só **Afterlight-Core** (as funcionalidades).

O Afterlight é gratuito e tudo continua gratuito. Se você curte a jornada, pode
[apoiar no GitHub Sponsors](https://github.com/sponsors/AlarconPedro).

## Créditos / Credits
Afterlight Patrons (US$ 5/month) — your name here. / Seu nome aqui.
