# Herd Hunt

A 3D hide-in-the-crowd game in a forest, made with **Godot 4.7 .NET (C#)**.
"Herd Hunt" is a placeholder name: rename it in `project.godot` and in the menu (`scripts/UI/Hud.cs`).

## How to open it
1. Extract the zip anywhere (for example `Documents/Godot Projects/HerdHunt`).
   If you had the previous (deer) version, **replace the whole folder**. Don't copy the new files
   over the old ones, or the old deer scripts will stay and break the build.
2. Launch **Godot .NET** (the version number ends with `mono`). Made for **4.7.x**.
3. Project Manager > **Import** > select `project.godot` > **Import & Edit**.
4. Wait for the first import, then press **Alt+B** (Build), then **F5** to play.

Different Godot version? In `HerdHunt.csproj`, change `4.7.2` in `Godot.NET.Sdk/4.7.2`
to your exact version (for example `4.5.1`), then build again.

There is nothing to set up: the forest, people, hunter, UI and controls are created by code.
`main.tscn` only contains one node with `Game.cs`.

## Your assets
- `assets/npc_face_wrap.png`: the picture wrapped all around every person's head (a faceted, low-poly
  sphere). It's a 2:1 image: the face is in the middle (front of the head) and curls fill the sides and back.
  Impostors and you wear it too, so nobody stands out.
- `assets/audio/music.ogg`: background music, loops forever.
- `assets/audio/voices/`: the "danger" voice lines. The closer you get to the hunter, the louder a random
  clip plays. It fades as you move away, and the music gets quieter while a voice is audible.
  In Hunter mode it works as a hot/cold hint: the closer you are to an awake impostor, the louder it gets
  (turn this off with `HunterModeHint` in `scripts/Core/AudioDirector.cs`).
  Drop more `.ogg`, `.wav` or `.mp3` files into this folder and they're used automatically.
- `assets/audio/snoring.ogg`: the snore.
- Volumes and distances: `scripts/Core/AudioDirector.cs` (`MusicVolumeDb`, `VoiceVolumeDb`, `NearDistance`, `FarDistance`).

## The map and the crowd
The forest is 50 x 50 m (`MapHalfSize` in `Game.cs`). The number of trees, bushes and rocks follows the
map size automatically. The hunter shows as a **red silhouette through trees, bushes and people**
(Godot's X-ray stencil mode; turn it off or change the colour in `HunterModel.cs`).

45 people in 3 wandering crowds (`PeoplePerCrowd` in `Game.cs`), each with random clothes and height. They move
**erratically**: sudden changes of direction, random sprints, sudden stops, and switching between
strolling and walking fast. Impostors look exactly the same.

## Game modes

### Play as an IMPOSTOR
You are one person in the crowd. Survive until the timer ends.
- Your **energy bar** drains (faster when sprinting). Walk up to an **energy drink** on the ground
  and press **E** to drink it.
- If your energy hits 0 you **fall asleep for 3 seconds and snore**, and your sleeping body **flashes red
  through the trees for 1 second**. The hunter hears it from across the map and comes running.
- The hunter can't tell who you are. She notices:
  - snoring
  - anyone picking up a can in front of her
  - people who move **too normally**: walking in a straight line for a long time, keeping the same
    pace, or standing still too long
  - people walking toward her
- The **Hunter suspicion** bar shows how suspicious she is of you. When it fills, she aims
  (red laser) and fires a dart. Trees and bushes block her view.
- Win if the timer ends. Lose if you get darted. She has unlimited darts.

### Energy drinks give away where you were
There are 10 cans on the map, and a can **fills your whole energy bar** by default (impostors start at 70%
and drain fast). But the moment you drink, a **beacon appears on that spot for 2 seconds**: a glowing yellow silhouette,
a ring, a beam of light and a big **!**, visible through walls (like the deer eating a mushroom in Oh Deer).
It stays where you drank - it doesn't follow you - so drink, then get lost in the crowd.
(In **Game settings** you can make it follow the drinker instead, and change the refill amount.)
The hunter hears a ping and gets a marker pointing at the spot, even off-screen. The AI hunter heads there.

### Play as the HUNTER
First person, with a tranquiliser rifle. 3 AI impostors hide in the crowd. They need energy drinks,
they head straight for them, they sometimes forget and fall asleep snoring, and they panic when you
keep your scope on them.
Dart all 3 before the time runs out. Darts are unlimited, with 3 seconds between shots, but darting an innocent
person costs 45 seconds.
Darted people fall asleep for the rest of the round. Darted innocent NPCs sleep silently; only impostors snore.

## LAN multiplayer (same Wi-Fi / network)
1 hunter vs up to 4 impostors (5 players). AI impostors are added so there are always at least 3 impostors.

**Everyone needs the same version of the game.** Easiest: copy this whole project folder to each
computer (or share it through your Git repo), open it in Godot .NET and press F5.
To play without Godot, export it: **Project > Export > Add > Windows Desktop** (Godot will offer to
download the export templates the first time), then share the exported folder.

**Host:** main menu > **Multiplayer (LAN)** > type your name > **HOST a game**. The lobby shows your IP
(for example `192.168.1.23`). Tell it to your friends. Choose the hunter (a player, **Random** or
**Take turns**), wait for everyone to appear in the list, then press **START**.

**Join:** main menu > **Multiplayer (LAN)** > type your name and the host's IP > **JOIN**.

The first time you host, Windows asks whether to allow the game on the network: tick
**Private networks** and click **Allow**. If friends can't connect, this is usually the cause
(you can also allow UDP port **7777** in the Windows firewall).

In a LAN game:
- the impostors' energy, drinks and snoring work like solo, but the snore is heard on every computer
- against a human hunter there is no suspicion bar. "SHE IS AIMING AT YOU" appears when her scope is on you
- the hunter wins when every impostor (human and AI) is asleep. The impostors win if the timer ends
  Darts are unlimited (one every 3 seconds). Darting an innocent person costs 45 seconds
- when an impostor runs out of energy, their sleeping body flashes **red through walls for 1 second**
  (along with the snore), so the hunter knows which way to go. Darted innocent people don't snore
- **spectator mode:** once you're darted, after a moment the camera follows the impostors still awake or the
  hunter. **Left click** = next, **right click** = previous
- at the end, the host can start the next round or go back to the lobby

**Test it alone on one computer:** in Godot, **Debug > Customize Run Instances...** > tick
**Enable Multiple Instances** and set 2 or 3 > OK. Press F5: several game windows open.
Host in one window, and join from the others with the IP `127.0.0.1`.

## Game settings
Main menu > **Game settings** (the host also has the button in the LAN lobby). Changes are saved on your
computer. In LAN games the host's settings are used for everyone.

| Setting | Options | Default |
|---|---|---|
| Drink beacon | **Shows where they drank** (stays on the spot for 2 s) or **Follows the drinker** | Shows where they drank |
| Follow time | 1 - 10 s (only when the beacon follows) | 3 s |
| Energy drink refill | 50%, 75% or 100% of the bar | 100% |
| Hunter reload time | 0.5 - 6 s between darts (AI and player hunter) | 3 s |
| New can appears after | 2 - 30 s after a can is drunk | 8 s |

## Controls
Keys are physical positions, so on AZERTY they automatically become **Z Q S D**.

| | Impostor | Hunter |
|---|---|---|
| Move | WASD | WASD |
| Sprint | Shift | Shift |
| Slow walk | Ctrl | |
| Drink a can | E | |
| Aim (scope) | | Right mouse (hold) |
| Fire a dart | | Left mouse |
| Free the mouse | Esc (click to capture again) | Esc |

## Project layout
```
assets/npc_face_wrap.png     the picture wrapped around every head
assets/audio/                music, danger voice lines, snore
scripts/
  Game.cs                    main logic, modes, win/lose, crowds, energy drinks
  Net/                       LAN multiplayer: Game.Net.cs (lobby, sync, events), NetSession, RemoteHunter
  Core/                      input setup, physics layers, mesh helpers, sounds, AudioDirector (music + voices)
  People/PersonBody.cs       movement, energy, sleeping/snoring, "how natural is this" measurement
  People/PersonModel.cs      low-poly person + animation (walk, sprint, drink, sleep)
  People/NpcAI.cs            erratic crowd behaviour
  People/ImpostorAI.cs       fake players for Hunter mode
  People/PlayerController.cs, CameraRig.cs
  Hunter/HunterModel.cs      the businesswoman hunter
  Hunter/HunterAI.cs         vision, hearing, suspicion, aiming, darts
  Hunter/HunterPlayer.cs     first-person hunter with tranquiliser rifle
  World/                     forest builder, energy drink, flying dart
  UI/                        menu, HUD, scope overlay
```

## Tuning
- Energy: `PersonBody.cs` (`DrainWalking`, `DrainSprinting`, `SleepSeconds`), `EnergyDrink.EnergyAmount`, `Game.DrinkCount`.
- How erratic the crowd is: `NpcAI.cs` (`AbruptTurnChance`, `SprintChance`).
- Hunter difficulty: `HunterAI.cs` (`LockThreshold`, `AimSeconds`, `ViewDistance`, `HearingDistance`, `Darts`)
  and the rules in `PersonBody.UpdateNaturalness()`.
- Performance: lower `PeoplePerCrowd` in `Game.cs`, or the densities at the top of `ForestBuilder.cs`.
