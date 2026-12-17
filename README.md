# Aviassembly Multiplayer

See your friends' planes fly in your world and play one campaign together, over Steam. Early version (0.6.0).

![Two planes on a runway](https://raw.githubusercontent.com/ogden-marrow/aviassembly-multiplayer/main/docs/flying.jpg)

An unofficial fan mod, not affiliated with the developer of Aviassembly.

## Use

Everyone installs the mod and starts the game through Steam. Open it with **Multiplayer** in the title or pause menu, or **F8**. The window shows the mod's version. Lobbies are open to Steam friends only.

## Playing together

1. One player clicks **Multiplayer** at the title screen. That opens a lobby. Click **Invite friends**.
2. Friends accept the Steam invite and see the lobby too.
3. The host chooses a save and presses **Play**. The host carries on where that save left off. Friends go into the hangar with the plane they last built in this host's game, or the host's plane the first time.

Already in a game? Press **Bring friends into this save**, and friends at the title screen are brought in. **Leave multiplayer** ends it; everyone keeps their copy.

While a friend edits their plane in the hangar, a small window shows it turning, live. Click it to fold it away. The multiplayer window lists the missions in progress.

## Updates

When a new version is out, the game asks whether to update. Click **Update now**, then restart the game. Turn this off with `AutoUpdate` in `BepInEx/config/aviassembly.multiplayer.cfg`.

## Shared saves

Everyone in a game shares scrap (research), unlocked parts (the tech tree), explored map, missions, random missions and put-out fires. Money earned from missions, contracts and fires is added for everyone. Spending, and money back from selling parts or undoing an edit, stay your own.

Friends play in a copy named `Shared - name`, and their own saves are not touched. Joining the same player again replaces that copy with theirs (the previous one is kept as `.plane.bak`). When sharing stops, everyone keeps their copy. Only the sharing player's save collects what everyone did while they play, so save it as you normally would.

Cargo, plane designs and where you are stay your own. Story scenes play for each player, and Steam achievements that follow from shared missions unlock for everyone. If two players unlock the same part or deliver the same mission in the same instant, it can count twice.

To check it alone, set `Echo = true` in `BepInEx/config/aviassembly.multiplayer.cfg`: a copy of your own plane flies beside you.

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
