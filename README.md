# Aviassembly Multiplayer

See your friends' planes fly in your world and play one campaign together, over Steam. Early version (0.3.1).

![Two planes on a runway](https://raw.githubusercontent.com/ogden-marrow/aviassembly-multiplayer/main/docs/flying.jpg)

An unofficial fan mod, not affiliated with the developer of Aviassembly.

## Use

1. Everyone installs the mod and starts the game through Steam.
2. A badge at the top of the screen shows the mod is running: grey when ready, green when online, red if something is wrong.
3. Click **Multiplayer** in the title or pause menu, or press **F8**. One player clicks **Host a game**, then **Invite friends**.
4. Friends accept the invite, or copy the lobby code and click **Join with copied code**. Lobbies are open to Steam friends only.
5. Everyone loads the same map (any campaign save, or the same sandbox map) and takes off.

## Playing together

1. Everyone opens Multiplayer at the title screen while in the same lobby.
2. Friends tap **I'm ready, wait for the host**.
3. The host taps **Choose a save to play together** and picks a save. It loads, is shared, and every ready friend is put into it.

If the host is already in a game, **Start playing together** shares that save instead.

## Updates

The mod checks GitHub for a new version when the game starts and downloads it. It installs the next time the game starts. Turn this off with `AutoUpdate` in `BepInEx/config/aviassembly.multiplayer.cfg`.

## Shared saves

1. One player loads a save and clicks **Share my save**.
2. Friends, from the title screen, open Multiplayer and click **Play in _name_'s save**. They start in the hangar.
3. From then on you all share scrap (research), unlocked parts (the tech tree), explored map, missions, random missions and put-out fires. Money earned by anyone is added for everyone, but what you spend comes only out of your own money.

Friends play in a copy named `Shared - name`, and their own saves are not touched. Joining the same player again replaces that copy with theirs (the previous one is kept as `.plane.bak`). When sharing stops, everyone keeps their copy. Only the sharing player's save collects what everyone did while they play, so save it as you normally would.

Cargo, plane designs and where you are stay your own. Story scenes play for each player, and Steam achievements that follow from shared missions unlock for everyone. If two players unlock the same part or deliver the same mission in the same instant, it can count twice.

To check it alone, turn on **Solo test**: a copy of your own plane flies beside you.

## Planes

Seen by each other: planes with their shape and paint, movement, propellers, rotating parts, lost parts and explosions. Up to 8 players.

Not shown: decals, landing gear retraction, engine sound and smoke. Planes pass through each other.

## Install by hand

Unzip `AviassemblyMultiplayer-full.zip` into the game folder, next to `Aviassembly.exe`.
On Linux (Proton), also set this Steam launch option: `WINEDLLOVERRIDES="winhttp=n,b" %command%`

To remove it, delete `BepInEx`, `winhttp.dll`, `doorstop_config.ini` and `.doorstop_version`.

## Build

`ci/build.sh` builds and packages without the game, using empty stand-ins for its code (`ci/stubs`). It needs the .NET 8 SDK, curl, unzip, zip and python3. GitHub runs it on every push, and a `v*` tag makes a release.

To build against the game itself, you need the .NET 8 SDK, the game, and BepInEx installed in the game folder.

```
cd src
dotnet build -c Release -p:Managed="<game>/Aviassembly_Data/Managed"
```

`package.sh <path to the built dll> <unzipped BepInEx folder>` makes the two zips in `dist`.

## License

[MIT](https://github.com/ogden-marrow/aviassembly-multiplayer/blob/main/LICENSE). BepInEx, included in the full zip, has its own license (LGPL-2.1).
