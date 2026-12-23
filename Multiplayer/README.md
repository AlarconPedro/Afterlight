# Afterlight Multiplayer (LMP-OPM 9.0)

Co-op edition of [Luna Multiplayer](https://github.com/LunaMultiplayer/LunaMultiplayer) (MIT license, based on 0.30.0)
for **Afterlight: Out of the Cradle** (https://github.com/AlarconPedro/Afterlight).
**It only connects LMP-OPM 9.0 clients to LMP-OPM 9.0 servers** — not compatible with the official LMP.
All players need the same mods (the Afterlight CKAN pack makes that easy); visual mods may differ.

## What changes from the official LMP
- **Crew on the same ship:** whoever is on board without piloting can go IVA, walk inside the ship (FreeIva), use the
  monitors (RPM/MAS) and use parts that don't move the ship (lights, science, panels). Piloting, staging, engines,
  decouplers, RCS, SAS, wheels etc. stay with whoever has control.
- **Colonies for everyone:** the server merges everyone's colonies (Kerbal Colonies), their facilities and buildings
  (Kerbal Konstructs) instead of one player's overwriting the other's. They show up when you join or reconnect.
- **Contracts only move forward:** a contract never goes back to an earlier state, a completed objective never goes
  back to pending, and objective progress is synced.
- **Funds, science and reputation added up:** each game sends its changes; the server adds them and sends the
  official total to everyone.

## Client (every player)
With CKAN: open [`AfterlightMultiplayer-9.0.1.ckan`](https://github.com/AlarconPedro/Afterlight/releases/download/v1.25.6/AfterlightMultiplayer-9.0.1.ckan) with File → Install from .ckan. By hand:
1. Close KSP (1.12.5).
2. Extract `LMP-OPM-<version>-Cliente.zip` **into the KSP folder** (it has `GameData/LunaMultiplayer` and
   `GameData/000_Harmony`). If you already have LunaMultiplayer, replace it. Don't install LunaMultiplayer from CKAN
   together with this one.
3. Start KSP and use the LMP button on the main menu to connect.

## Server (whoever hosts)
1. Download the zip for your system and extract it anywhere. No .NET install needed.
2. Run the server: Mac/Linux `./Server` inside `LMP-OPM-Servidor` (on Mac, if it is blocked:
   `xattr -dr com.apple.quarantine .`); Windows `Server.exe`.
3. The first run creates the `Config` folder (default port **8800 UDP**). To play over the internet, forward port
   8800 UDP on your router.
4. Players connect to the host's IP.

## Source and build
This folder is the full source of the 9.0.1 release (MIT, see `LICENSE`), a modified version of Luna Multiplayer by
Gabriel Vazquez and contributors; the original readme is `README-LunaMultiplayer.md`. Files we have no right to
redistribute (Unity player binaries and the KSP library archive) and the original CI settings were left out: the build
takes the KSP libraries from your own KSP 1.12.5.

`./build.sh` (Mac/Linux, .NET SDK 10). Set `KSP_MANAGED` to the `Managed` folder of your KSP if it isn't found.

---

# Afterlight Multiplayer (LMP-OPM 9.0) — português

Versão própria do [Luna Multiplayer](https://github.com/LunaMultiplayer/LunaMultiplayer) (licença MIT), baseada na 0.30.0.
**Só conecta LMP-OPM 9.0 com servidor LMP-OPM 9.0** (versão travada).

## O que muda em relação ao LMP oficial
- **Tripulação na mesma nave:** quem está a bordo sem pilotar pode entrar no IVA, andar pela nave (FreeIva), usar monitores (RPM/MAS) e mexer em peças que não afetam o movimento (luzes, ciência, painéis). Pilotar, estágios, motores, desacopladores, RCS, SAS, rodas etc. continuam só com quem tem o controle.
- **Colônias para todos:** o servidor junta as colônias (Kerbal Colonies), as instalações e os prédios (Kerbal Konstructs) de todos os jogadores em vez de um apagar o do outro. Aparecem ao entrar/reconectar.
- **Contratos só andam para frente:** contrato nunca volta de estado, objetivo cumprido nunca volta a pendente, e o progresso dos objetivos é sincronizado.
- **Fundos, ciência e reputação somados:** cada jogo manda a variação; o servidor soma e devolve o total oficial a todos.

## Cliente (cada jogador)
Pelo CKAN: abra o [`AfterlightMultiplayer-9.0.1.ckan`](https://github.com/AlarconPedro/Afterlight/releases/download/v1.25.6/AfterlightMultiplayer-9.0.1.ckan) em Arquivo → Instalar de .ckan. À mão:
1. Feche o KSP (1.12.5).
2. Extraia `LMP-OPM-9.0.1-Cliente.zip` **dentro da pasta do KSP** (ele traz `GameData/LunaMultiplayer` e `GameData/000_Harmony`). Se já houver um LunaMultiplayer, substitua.
3. Abra o KSP e use o botão do LMP no menu principal para conectar.

## Servidor (quem hospeda)
1. Baixe o zip do seu sistema e extraia em qualquer pasta.
2. Rode o servidor:
   - Mac/Linux: `./Server` dentro da pasta `LMP-OPM-Servidor` (no Mac, se bloquear: `xattr -dr com.apple.quarantine .`)
   - Windows: `Server.exe`
3. Na primeira execução ele cria a pasta `Config` com as configurações (porta padrão **8800 UDP**). Para jogar pela internet, libere/encaminhe a porta 8800 UDP no roteador.
4. Os jogadores conectam pelo IP do host.

Código-fonte: esta pasta (licença MIT). Compilar: `./build.sh`, com o .NET SDK 10 e o KSP 1.12.5 instalado (`KSP_MANAGED` aponta para a pasta `Managed` do jogo).
