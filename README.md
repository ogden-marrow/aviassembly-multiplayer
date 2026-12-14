# Aviassembly Multiplayer

See your friends' planes fly in your world, over Steam. Early version (0.1.0).

![Two planes on a runway](docs/flying.jpg)

An unofficial fan mod, not affiliated with the developer of Aviassembly.

## Use

1. Everyone installs the mod and starts the game through Steam.
2. A badge at the top of the screen shows the mod is running: grey when ready, green when online, red if something is wrong.
3. Click **Multiplayer** in the title or pause menu, or press **F8**. One player clicks **Host a game**, then **Invite friends**.
4. Friends accept the invite, or copy the lobby code and click **Join with copied code**. Lobbies are open to Steam friends only.
5. Everyone loads the same map (any campaign save, or the same sandbox map) and takes off.

To check it alone, turn on **Solo test**: a copy of your own plane flies beside you.

## What is shared

Planes with their shape and paint, movement, propellers, rotating parts, lost parts and explosions. Up to 8 players.

Not shared: decals, landing gear retraction, engine sound and smoke, collisions, money, contracts and building.

## Install by hand

Unzip `AviassemblyMultiplayer-full.zip` into the game folder, next to `Aviassembly.exe`.
On Linux (Proton), also set this Steam launch option: `WINEDLLOVERRIDES="winhttp=n,b" %command%`

To remove it, delete `BepInEx`, `winhttp.dll`, `doorstop_config.ini` and `.doorstop_version`.

## Build

Needs the .NET 8 SDK, the game, and BepInEx installed in the game folder.

```
cd src
dotnet build -c Release -p:Managed="<game>/Aviassembly_Data/Managed"
```

`package.sh <path to the built dll> <unzipped BepInEx folder>` makes the two zips in `dist`.
