![Afterlight: Out of the Cradle](imagens/afterlight-banner.png)

# Afterlight: Out of the Cradle

*"A planet is the cradle of mind, but one cannot live in a cradle forever."* — Konstantin Tsiolkovsky

Leave the cradle. Cross the darkness of a black hole. Be guided by Anubis through the realm of dead stars, and start
again on a new Gaia. **Afterlight** is a gameplay modpack for Kerbal Space Program 1.12.x about building interplanetary
colonies from nothing, across four star systems linked by wormholes: Kerbol (with Outer Planets Mod), Kcalbeloh,
Cosmic Serenity (Anubis) and Starpunk Cluster (Agaea).

It brings **no graphics mods**: bring your own visuals (EVE, Scatterer, Parallax…) for the full experience, or play
with the features alone.

> In-game texts in **English** and **Brazilian Portuguese**: Afterlight follows the language of your KSP, and any other
> language gets English. Translations are welcome: copy `GameData/OPMIntegracoes/Traducoes/en-us.cfg`.

[![Sponsor](https://img.shields.io/badge/Sponsor-Afterlight-ea4aaa?logo=githubsponsors)](https://github.com/sponsors/AlarconPedro)
Afterlight is free, and every feature stays free. If you enjoy the journey, you can
[support it on GitHub Sponsors](https://github.com/sponsors/AlarconPedro).

Questions, ideas or bugs? Join the [topic on the KSP forum](https://forum.kerbalspaceprogram.com/topic/232433-112x-afterlight-out-of-the-cradle-build-interplanetary-colonies-from-nothing-across-four-star-systems-v1257/) or open an [issue](https://github.com/AlarconPedro/Afterlight/issues).

## What you will do

### Leave the cradle — four star systems linked by wormholes
- **Kerbol**, expanded by **Outer Planets Mod** (Sarnus and its rings, Urlum, Neidon, Plock).
- **Kcalbeloh**, a system around a supermassive black hole — reached through the wormhole at **Sarnus**.
- **Anubis** (Cosmic Serenity), a pulsar and the worlds it ravaged — reached through the wormhole at **Eeloo**.
- **Agaea** (Starpunk Cluster), a young star still wrapped in its planet-forming disk — reached through the wormhole at **Jool**.
- The **sky changes with the star system** you are in, or the one you look at on the map.

### Build bases with what the planet gives you
- **Mine** the ground: Ore, Metal Ore, **rare metal ore** and **water ice**, each with its own color on the resource
  overlay and the scanners. Rare metals are scarcer on harder career difficulties (set when you create the game).
- **Refine**: smelters turn ore into metal and rare metal ore into refined rare metal; workshops turn them into
  RocketParts and **advanced components**. High-tech parts (cockpits, science, engines, reactors, electronics) need
  advanced components to be built off-Kerbin; simple parts (tanks, structure) don't.
- **Build in place, VAB-style**: the base workshop (Planetary Base hub and dome, Extraplanetary Launchpads workshops)
  opens a part list like the VAB. Pick a part, snap the ghost to a free node, rotate and offset it, confirm — and a
  **construction site** appears: scaffolding that follows the terrain, crates and tools on the ground, and your kerbals
  walking around it, picking tools and working, with construction sounds. When the work is done, the part is attached
  to the base.
- **Several works at once**, each with a priority. Engineers are split by priority (the best ones go to the most
  important work), or assigned by hand. Work shifts: day, night or full-time (full-time eats more food and oxygen).
- **Blueprints**: save a base in the VAB and the workshop builds it piece by piece.
- **Launch from other worlds** with Extraplanetary Launchpads: build whole ships at your colony's launchpad or
  orbital dock.

### Keep your colonies alive
- **Kerbal Colonies** buildings (habitats, greenhouses, mines, factories, launchpads) with a real economy.
- **Colonists eat, drink and breathe** (TAC Life Support rates): greenhouses make food and oxygen, recyclers recover
  water and air, waste becomes fertilizer. Run out, and colonists start dying (can be turned off).
- **Colony panel** (toolbar button): every base on every planet in one window — works, engineers, RocketParts in stock
  and needed, cost and time of each work, when everything will be ready, and a crew simulator ("what if I had 6
  engineers?"). Plus the settings of every feature.
- **Colonization career branch**: seven new tech nodes, from the first outpost to off-world industry, so colonies
  arrive at the right time in a career.

### Play together — co-op multiplayer
Afterlight is built for **co-op on Luna Multiplayer**. Construction sites and kerbals at work are synced, because they
are rebuilt from each base's saved work queue. The **Afterlight edition of Luna Multiplayer** ([separate download](https://github.com/AlarconPedro/Afterlight/releases/tag/multiplayer-v9.0.1), [source code](Multiplayer):
client for every player, ready-to-run servers for Windows, Mac and Linux) adds:
- **Crew on the same ship**: whoever is on board without piloting can go IVA, walk inside the ship, use the monitors
  and run science, lights and panels. Piloting, staging and engines stay with the pilot.
- **Shared colonies**: everyone's colonies and buildings are merged by the server instead of overwriting each other.
- **Shared career**: funds, science and reputation are added up; contracts only move forward.

### What the multiplayer sends over the network
Afterlight itself contacts nothing. The multiplayer client asks for consent on first use and then:
- sends your player name, a device identifier (used to recognize you) and your KSP and mod information to the server you join, which also sees your IP address;
- contacts Luna Multiplayer's master servers and their lists on GitHub for the public server list, plus time servers (such as NIST) and public IP lookup services.

A server you host is listed publicly by default; set `RegisterWithMasterServer` to `false` in its `Config` folder to turn that off.

### Quality of life
- **Mini-map** of the body you are orbiting (once it has been scanned), with day and night.
- **Faster IVA**: the outside world is only drawn when you can see it through a window — measured 11–13 → 38–42 FPS
  inside a base greenhouse, with no visual difference.
- **762 parts translated** to Brazilian Portuguese (English stays as it was).

### What the full CKAN pack brings
Install **Afterlight** and keep the **recommended** mods checked (CKAN checks them by default): the four star systems;
Planetary Base Systems, Station Parts Expansion Redux, Near Future Spacecraft, Sterling Systems, OPT Spaceplanes,
Planetside Exploration Technologies and Stockalike Structures parts; KIS/KAS, DeepFreeze, SystemHeat; MechJeb, Kerbal
Engineer, TAC Life Support and a full IVA set (RasterPropMonitor, ASET, MAS, FreeIva, Reviva…). **Suggested** (your
choice): EVE, Scatterer, Parallax, TUFX, Waterfall, ReStock and other visual mods.

## Install
**With CKAN, today:** Afterlight is waiting for approval in the CKAN index, so it does not show up in the search yet.
Download [`Afterlight-1.26.0.ckan`](https://github.com/AlarconPedro/Afterlight/releases/download/v1.26.0/Afterlight-1.26.0.ckan)
and [`AfterlightMultiplayer-9.0.1.ckan`](https://github.com/AlarconPedro/Afterlight/releases/download/v1.26.0/AfterlightMultiplayer-9.0.1.ckan)
(the co-op client), then in CKAN use File → Install from .ckan and select **both files at once**. Keep the recommended mods checked to get the whole pack (the four
star systems, bases, colonies, parts, tools, TAC Life Support and the IVA set). If CKAN asks for a KSPBurst provider,
pick **KSPBurst (KSPBurst Compiler)**: choosing KSPBurst-Lite there installs a version that is too old.

**Graphics mods are your choice.** Afterlight only suggests them, but some of the star systems recommend EVE, Scatterer
and Parallax themselves, so CKAN may show those checked: uncheck them if you don't want them (Parallax alone is over
3 GB).

Once Afterlight is in the index, you can search for it in CKAN as usual, and the multiplayer client comes along as a
recommended mod. Playing alone? You can leave it out. Whoever hosts also needs the
[server](https://github.com/AlarconPedro/Afterlight/releases/tag/multiplayer-v9.0.1). `Afterlight-Modpack.ckan` (the exact full
list) also only works from then on.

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

Dúvidas, ideias ou erros? Use o [tópico no fórum do KSP](https://forum.kerbalspaceprogram.com/topic/232433-112x-afterlight-out-of-the-cradle-build-interplanetary-colonies-from-nothing-across-four-star-systems-v1257/) ou abra uma [issue](https://github.com/AlarconPedro/Afterlight/issues).

## O que você vai fazer
- **Quatro sistemas estelares ligados por buracos de minhoca**: Kerbol com o Outer Planets Mod; Kcalbeloh e o seu
  buraco negro (pelo buraco de minhoca de Sarnus); Anubis, a pulsar e os mundos que ela devastou (por Eeloo); Agaea,
  a estrela jovem com o disco onde planetas ainda se formam (por Jool). O céu muda de acordo com o sistema.
- **Bases com o que o planeta dá**: minere minério, Metal Ore, **minério de metal raro** e **gelo de água** (cada um com
  sua cor no mapa de recursos e nos scanners). Funda, refine e fabrique RocketParts e **componentes avançados** — peças
  de alta tecnologia precisam deles para serem construídas fora de Kerbin. Metal raro é mais escasso nas dificuldades
  maiores da carreira.
- **Construção no estilo do VAB**: a oficina da base abre uma lista de peças como a do VAB; encaixe o fantasma num nó
  livre e confirme. Surge um **canteiro de obras** com andaime seguindo o relevo, caixas e ferramentas no chão e os
  kerbals trabalhando, com sons de obra. Várias obras ao mesmo tempo com prioridade, engenheiros divididos
  automaticamente ou à mão, turnos diurno, noturno ou integral, e plantas salvas no VAB construídas peça por peça.
  Com o Extraplanetary Launchpads, lance naves inteiras da sua colônia.
- **Colônias vivas**: prédios do Kerbal Colonies; colonos comem, bebem e respiram (taxas do TAC), estufas produzem
  comida e oxigênio, recicladores recuperam água e ar, resíduos viram fertilizante. **Painel das colônias** com todas
  as bases de todos os planetas, custos, prazos e simulador de equipe. **Ramo Colonização** na árvore da carreira.
- **Multiplayer cooperativo**: feito para jogar junto no Luna Multiplayer — canteiros e kerbals trabalhando aparecem
  para todos. A **edição Afterlight do Luna Multiplayer** ([download separado](https://github.com/AlarconPedro/Afterlight/releases/tag/multiplayer-v9.0.1), [código-fonte](Multiplayer): cliente para cada jogador e servidor pronto para Windows, Mac e Linux) põe a tripulação
  na mesma nave (IVA, andar por dentro, monitores, ciência), junta as colônias de todos os jogadores e soma fundos,
  ciência e reputação na carreira.
- **Conforto**: minimapa dos corpos escaneados, IVA mais rápido (11–13 → 38–42 FPS numa estufa, sem diferença visual),
  762 peças traduzidas para o português, e textos do jogo em português ou inglês, conforme o idioma do seu KSP.

**Não traz mods gráficos**: com eles a experiência é completa; sem eles, fica a funcionalidade.

**Pelo CKAN, hoje:** o Afterlight aguarda aprovação no índice do CKAN e ainda não aparece na busca. Baixe o
[`Afterlight-1.26.0.ckan`](https://github.com/AlarconPedro/Afterlight/releases/download/v1.26.0/Afterlight-1.26.0.ckan)
e o [`AfterlightMultiplayer-9.0.1.ckan`](https://github.com/AlarconPedro/Afterlight/releases/download/v1.26.0/AfterlightMultiplayer-9.0.1.ckan)
(o cliente do multiplayer), vá no CKAN em Arquivo → Instalar de .ckan e selecione **os dois arquivos de uma vez**. Deixe marcados os mods recomendados para ter o pacote completo (os
quatro sistemas, peças de bases e estações, ferramentas, TAC e IVA). Se o CKAN perguntar qual KSPBurst usar, escolha
**KSPBurst (KSPBurst Compiler)**: o KSPBurst-Lite, nessa pergunta, instala uma versão antiga demais.

**Os gráficos são escolha sua.** O Afterlight só os sugere, mas alguns dos sistemas estelares recomendam EVE, Scatterer
e Parallax por conta própria, e o CKAN pode mostrá-los marcados: desmarque se não quiser (só o Parallax passa de 3 GB).

Quando o Afterlight entrar no índice, é só procurar por ele no CKAN, e o cliente do multiplayer vem junto como
recomendado. Vai jogar sozinho? Pode deixar de fora. Quem hospeda também precisa do
[servidor](https://github.com/AlarconPedro/Afterlight/releases/tag/multiplayer-v9.0.1). O `Afterlight-Modpack.ckan` (a lista exata) também
só funciona a partir daí.

O Afterlight é gratuito e tudo continua gratuito. Se você curte a jornada, pode
[apoiar no GitHub Sponsors](https://github.com/sponsors/AlarconPedro).

## Créditos / Credits
Afterlight Patrons (US$ 5/month) — your name here. / Seu nome aqui.
