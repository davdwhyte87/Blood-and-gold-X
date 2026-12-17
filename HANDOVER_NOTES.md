# Blood and Gold X: handover notes (2026-12-16, updated 20:25)

## Game concept
- **Open-world action game in the style of GTA Vice City**, set on **BurnHill Island**. It is NOT an extraction shooter.
- Story: Carlos Frederico, a Portuguese politician and military general, hid much of his loot on BurnHill Island. He is assassinated by the Russian government, the location of his gold leaks, and every bounty hunter on the dark web comes looking for it.

## Build phases (agreed plan)
1. **Mechanics and systems** (current phase): player actions, combat, vehicles (cars and boats), minimap and waypoints, **mission framework** (triggers, objectives, fail states, checkpoints), heat/bounty system (hunters, then Russian agents), save/load, a **basic traffic and pedestrian prototype**, and a performance check on a real phone.
2. **Environment**: block out BurnHill Island (ProBuilder) → test mechanics against it (road width vs car speed, sight lines, travel times) → art pass.
3. **Mission design**: Carlos's story, the leak, the clue hunt, rival hunters. Built on the phase 1 systems.
4. **Polish**: music, sound, crowd and traffic variety and density, effects, UI, performance tuning.
- Tip given: take **one district** all the way through phases 2–4 before doing the whole island.
- Suggested order for phase 1: minimap and waypoints → mission framework → vehicles → heat system → rival hunters → treasure clues.

## Working with the user
- **Keep token use low.** For any feature bigger than a tweak, research briefly, **post a short plan and wait for approval** before building. Ask when the direction is unclear.
- When asked to "examine" or "tell me what's wrong", only report; **don't change anything**.
- **Never edit audio files** (no cutting, normalizing or re-encoding). Play the user's files exactly as they are. Claude can't hear, so the user judges sound.
  - Exception the user asked for: cutting **copies** into single sounds losslessly (sample-exact, cut at zero crossings, no fades). Originals stay untouched. New sounds are imported as **PCM** (no Vorbis).
- New sounds and models are usually in `Downloads` or `Documents/blender/bag/assets`; ask for read access to that folder.
- Don't add things nobody asked for. If a change is disliked, revert it fully.
- Reply concisely. Test in Play mode before reporting, and say what was measured.

## Project
- Unity **6.6 (6000.6.11f1)**, URP, mobile third-person shooter (iOS and Android, landscape). Path: `C:\Users\david john\Documents\Projects\Unity\Blood and gold X`
- Scene: `Assets/Scenes/Playground.unity`. Player prefab: `Assets/Prefabs/Jack_Player.prefab`. Guard prefab: `Assets/Prefabs/Guard.prefab`.
- Models are made in Blender: `Documents/blender/bag/` (models/jack, assets = weapons/props, guard). Animations come from Mixamo packs in `Assets/Animations/` (Male Locomotion, Basic Shooter, Rifle Pack, Pistol Pack). Jack's rig is `ARM_jack`, 31 bones, Humanoid with a T-pose reference built in import code. The guard uses the same rig.
- Packages: Cinemachine 3 (`Unity.Cinemachine` namespace), Input System only, AI Navigation (NavMeshSurface on the `NavMesh` object). The Animation Rigging package was installed, then **removed**.
- **Git:** repo on `main`, **no commits yet**. `.gitignore` is a **whitelist** (rewritten 2026-12-17 at the user's request): everything is ignored except `Assets/` (minus Screenshots, _tmpcheck, TutorialInfo, Readme.asset), `ProjectSettings/`, `Packages/manifest.json` + `packages-lock.json`, `.gitignore`, `.gitattributes`, `HANDOVER_NOTES.md`. Earlier, 14,786 Library files plus .utmp/.sln/.csproj had been staged by mistake; they were unstaged (index only, nothing deleted). Staged now: 641 files, 92 MB, ready for the first commit. No LFS yet. Over the device bridge, git is slow and leaves `.git/index.lock` if a call times out: work on a copy (`GIT_INDEX_FILE=/tmp/index.work`), then copy it back. Backups: old ignore file and old index in `_to_delete/`. Removed files are parked in `_to_delete/` in the project root (outside Assets, git-ignored)

## Tools Claude used
- The Unity MCP (`mcp__remote-devices__unityMCP__*`). `execute_code` with `compiler: codedom` (C# 6) is the most reliable. Write `UnityEngine.Object` (not `Object`), and pass `safety_checks` true.
- `device_bash` often answers "Workspace still starting". Fallbacks: file I/O through Unity `execute_code` (System.IO works), and `device_stage_files` → edit in the cloud container → `device_commit_files` (commit needs `expectedMtimeMs` from a fresh stage). **Re-staging overwrites the earlier staged copy**, so keep originals in `/mnt/user-data/outputs` before editing.
- `device_bash` gives a Linux shell with the project at `$HOME/mnt/Blood and gold X` and Downloads at `$HOME/mnt/Downloads`. Python and ffmpeg are available. Deleting files needs permission, so move files to `_to_delete/` instead.
- **Play-mode testing:** set `EditorApplication.isPaused = true`, then call `EditorApplication.Step()` in loops; each step is 0.02 s.
  - Drive input by reflection: `VirtualJoystick` `<Value>k__BackingField`; `TouchButton` `IsHeld` property and `pressLatched` field; `PlayerInputReader` `aimToggled` field.
  - Screenshots: `manage_camera` with `camera: "Main Camera"`. Overlay UI is not captured when paused.
- Prefab edits: `PrefabUtility.LoadPrefabContents` → edit → `SaveAsPrefabAsset` → `UnloadPrefabContents`. Save the scene with `EditorSceneManager.SaveScene`. Check `EditorApplication.isPlaying` first, because the user often has Play running.

## Systems (scripts in `Assets/Scripts/`)
- **Input** `Input/PlayerInputReader`. Actions are created in code.
  - Move: WASD, stick, or the on-screen joystick. Sprint: Shift. Jump: Space.
  - **Fire**: left mouse, **F**, RT, or the FIRE buttons. **Aim**: right mouse, LT, or the AIM button (toggle). **Pick up**: **E**. Reload: R. Heal: H. Slots: 1 and 2. Switch weapon: X. Strafe: Left Ctrl or the STRAFE button.
  - The old sword attack is on gamepad West only.
- **Movement** `Player/JackController`: walk 1.6, run 3.7, turn in place, strafe mode (`AimOverride`), `ForceWalk`, and weapon movement profiles from `WeaponHolder`.
  - Rifle `speedMultiplier` is 0.84, so the rifle run is 3.1 m/s, matching the low-carry run clip `rifle run carry` (3.11 m/s).
- **Camera:** one `PlayerCamera` (CinemachineCamera + ThirdPersonFollow: shoulder 0.45, distance 3.6, FOV 55) plus `CameraRig/CameraLookInput`, which drives the `CameraTarget` (y 1.55). That script also handles look input, recoil climb, `SensitivityScale` and `AddLookOffset`.
- **Weapons**
  - `Player/WeaponHolder`: puts the gun in the hands by lining it up from the right palm to the left palm via `Grip_L`; the pistol is placed relative to the chest.
  - `Player/WeaponFire`: hitscan from the camera centre (`AimPoint`), then a check from the muzzle (`MuzzleBlocked`). Also spread and bloom, recoil (reduced while aiming: kick 25%, shake 30%, climb 60%), auto-reload, reload animation (rifle only, upper-body layer), tracers, impacts and sounds.
  - `Player/WeaponAim`: **rifle only**. Moves the single camera in (FOV 38, distance 2.0, shoulder (0.55, 0.05, 0)), spread ×0.45, look ×0.6, walk only, and aim assist for touch and gamepad (slowdown plus a pull toward the nearest guard).
  - **Headshots:** `Combat/Hitbox.cs` marks the guard's `HeadHitbox` sphere (r 0.14, on the head bone). The guard's body capsule now ends at 1.50 m. `ItemDefinition.headshotMultiplier` defaults to 2. `DamageInfo.isHeadshot`; `WeaponFire.LastHitHeadshot`; the crosshair hit marker turns gold on a headshot.
  - `Player/AimAtCrosshair`: turns spine and chest after the animation so the barrel points at `AimPoint` while aiming or firing (measured 0° off). While the rifle is just held, the upper body tilts up and down with the camera (works well standing and walking, weak while running).
- **Footsteps:** `Audio/Footsteps` on JackModel receives `OnFootstep` animation events (int 0 L, 1 R, 2 landing). Events sit in the FBX import settings of the walk, run, strafe and backwards clips (plain, rifle, pistol) and `Jump_Land`. 18 single steps in `Sounds/Footsteps` (cut from the user's 2 run recordings). The guard has the same component with no clips, so it is silent. Possibly needing a nudge: right strafe walking, rifle run, pistol walk backward.
- **Chests:** `Items/Chest` plays `SFX_Chest_Open_01/02` at random and pops the loot out in an arc (collectable only after landing). `Loot_Chest`: gold 40, rifle ammo 20, pistol ammo 20, health kit 12, rifle 4, pistol 4.
- **Items and pickups:** `ItemDefinition` ScriptableObjects in `Assets/Items/`. Rifle item: `Weapon_Rifle_01` ("Rifle 1", fire interval 0.1, magazine 30, reload 2 s, damage 20).
  - Gold uses the user's model `Models/Props/SM_Pickup_GoldBar_01.fbx` (Gold.worldModel). The props palette was updated from Blender (swatch 14 is now gold).
  - Gold, ammo and health kits are collected automatically on touch; **gold no longer flies to Jack**. Weapons and chests are picked up with E.
  - Related scripts: `Inventory`, `PickupCollector`, `PickupPool`, `Chest`, `LootTable`.
- **Health:** `PlayerHealth` heals over time from kits, drops weapons on death, and respawns Jack after 1.5 s.
- **Enemies**
  - `Combat/EnemyHealth`: shield 50 then health 100, hit flash, upper-body hit-reaction layer, drops loot, plays an elimination sound, keeps the static `All` list used by aim assist.
  - `AI/EnemyAI` uses the NavMesh and has Patrol, Combat and Search states; it sees 28 m and hears noise.
  - `AI/EnemyWeapon` fires bursts (6 damage, 3.4° spread).
  - `AI/GuardSpawnPoint`: three spawns about 80 m from Jack's start, 10 s respawn.
- **Effects:** `Effects/HitEffects` (sparks: blue shield, white health), `EnemyFX` (rim flash, 1 s dissolve with cyan pixels), `BeamOut`, `MuzzleFlash`.
- **Audio** (`Effects/WeaponAudio` = `GunAudio`, `Audio/WorldSound`, `Audio/PickupAudio`)
  - Gun: plays the original burst file while firing and fades it out 0.06 s after release.
  - Guards' guns: 3D, with falloff to 120 m, muffling and echo by distance.
  - Pickup sounds: one per item type. Gold = `SFX_Pickup_Gold_02`, ammo = `SFX_Pickup_Ammo_02` (01 and 04 are unused alternatives).
  - Reload: `SFX_Rifle_01_Reload` (from the user's sound #2), started 0.25 s in.
  - Sounds live in `Assets/Sounds/` (Pickups, Enemies, Weapons/Rifles/Rifle_01, Weapons/Rifles/_Unassigned).
- **Vehicles** (`Scripts/Vehicles/`, added 2026-12-16). Prefab `Prefabs/Vehicles/SED1.prefab`; one placed in Playground under `Vehicles` at (-4, 0, -3.5) facing -X (open lane to x≈-97).
  - Models: `Models/Vehicles/SED1/` (copies of `Documents/blender/bag/assets/Cars/SED1`: Good / Damaged / Wrecked FBX, URP materials `M_SED1_*`). ORM was repacked into **copies** `T_SED1_*_MS.png` (R metal, G AO, A smoothness) for URP Lit; originals untouched.
  - **Import quirk:** the door and wheel `*_LOD*` meshes come in rotated 90° off their pivots (Blender export with `bake_space_transform` on nested children). The prefab overrides them to local zero. Better fixed in `sed1_export.py`. Unity 6 imports the `UCX_*` meshes as convex MeshColliders automatically; those are the car's body colliders.
  - `VehicleController`: arcade, 4 WheelColliders, RWD 1,200 Nm per wheel, 1,200 kg, top speed 110 km/h, reverse 28 km/h, steering 34° narrowing to 9° by 100 km/h, ABS, handbrake (rear lock + 45% rear grip), anti-roll, downforce. Brake held when stopped = reverse.
  - `PlayerVehicleUser` (on Jack): DRIVE button / **E** / pad B within 2.2 m of a door (the car wins over a pickup). Jack is hidden, parented to `DriverSeat`, on-foot scripts off. Drive: GAS / BRAKE-REVERSE / ◄ ► / HAND BRAKE buttons, W S A D + Space, pad RT LT stick A. EXIT / E gets out on the driver side (passenger side, then roof, if blocked). Pickups still auto-collect while driving.
  - `VehicleCamera` (scene object `VehicleCamera`): CinemachineFollow chase cam (offset 0, 2.4, -6.5), priority 30 while driving.
  - `VehicleHUD` (on TouchControls): builds DRIVE, the driving panel, speed and a CAR health bar; hides joystick, jump, strafe, and (via `PickupHUD.SetDriving`) FIRE, AIM and PICK UP.
  - `VehicleHealth` (IDamageable, 1,000 HP): crash damage = (impact Δv − 4 m/s) × 25. Below 60% Damaged model + light smoke, 90% power. Below 25% Wrecked model + black smoke, 70% power, 2.5° pull. **0 HP from gunfire or an explosion → fire, explodes after 4 s** (7 m radius, 160 damage falloff, throws Jack out first, burnt tint). **0 HP from a crash → engine dies and smokes, no explosion.** Dead or destroyed cars can't be entered.
  - `VehicleFX`: smoke, fire and explosion particles built in code (`Effects/Vehicles/M_VehicleSmoke`, `M_VehicleFire`, `T_SoftPuff`).
  - `VehicleAudio` (3D on the car; byte-identical copies from Downloads in `Sounds/Vehicles/`, imported as PCM; only volume and pitch change at playback):
    - Start `SFX_Car_Engine_Start_01` (= Sedan_engine_start #2) plays on entering; the car can't drive for `engineStartSeconds` 1.4 s (VehicleController), then the loops fade in and the start fades out.
    - Idle `SFX_Car_Engine_Idle_01` (= Steady constant car #3, deep) when stopped or coasting. Acceleration `SFX_Car_Engine_Rev_01` (= Steady constant car #1, **the user's acceleration sound**) pitched by an automatic 5-speed gearbox (sound only): upshifts 22 / 45 / 70 / 92 km/h, pitch 0.8 to 1.5 through each gear, volume dip 0.18 s per shift, downshift 6 km/h lower. Wrecked: acceleration layer swaps to `SFX_Car_Engine_Broken_01`.
    - Tyre screech `SFX_Car_TyreScreech_01/02` (random pick) only when drifting (sideways slip above 15 km/h), braking hard above 15 km/h, or on the handbrake. Wheelspin under acceleration is deliberately ignored (the user flagged screech while driving straight). Crash `SFX_Car_Crash_01` per impact (Δv > 1.5 m/s), volume by impact, random pitch 0.85 to 1.15. Doors `SFX_Car_Door_Enter_01` / `Exit_01` (door #3 / #4).
    - Loops: two players loop the whole clip natively, half a clip apart, volume sin/cos of their own position, so the clips need no loop points and pauses don't break them. (Timing a loop per frame failed: the editor pauses audio when unfocused, and `isPlaying` goes false.)
    - Unused downloads: door #2, engine start #3.
  - Audio testing tip: Unity pauses audio while the editor is unfocused; set `Application.runInBackground = true` at runtime for MCP tests, and keep the car on the 200 m floor (a falling car's sounds are dropped).
  - Guards (`EnemyAI`) now aim at Jack's car and count a hit on it as seeing him.
  - Measured: 0 to 79 km/h in 4.6 s, 79 km/h to 0 in 2.1 s / 22 m, full lock at ~40 km/h turns 169° in 2 s, handbrake from 64 km/h spins 167°, roll under 1.5°.
- **Audio mixer** `Assets/Audio/Resources/MainMixer.mixer` (built 2026-12-16): Master (Compressor as a gentle limiter: threshold -3 dB, attack 5 ms, release 80 ms) > Music, UI, SFX > Weapons, Vehicles (**Engine**, **Tyres**, **Body** = crash + doors; the user asked for engine and screech on separate channels), Footsteps, Pickups, World. Every group's volume is exposed as `<Group>Volume` (dB).
  - `Audio/AudioRouting` (static): `Route(source, SoundChannel.X)` sets the source's mixer group; `SetVolume("Engine", 0..1)` for future settings sliders. All sounds are created in code and routed: Footsteps, PickupAudio and Chest → Pickups, GunAudio and player reload → Weapons, `WorldSound.Play` (new optional `channel` argument, default World; guard reloads → Weapons, eliminations → World), VehicleAudio → Engine / Tyres / Body. Music is empty for now.
  - The mixer was created through Unity's internal editor API by reflection (no public API). If it ever needs rebuilding, it's easier to edit it in the Audio Mixer window.
- **UI:** `UI/PickupHUD` builds the touch HUD at runtime (health, gold, slots, FIRE, AIM (rifle only), PICK UP, HEAL, damage flash). `UI/CrosshairHUD` greys out when the muzzle is blocked.

## History: tried and rejected (don't repeat without asking)
- A full-screen sniper scope: the user said it covered the screen and hid the buttons.
- A two-camera aim with Animation Rigging left-hand IK and a firing animation: built from the user's spec, then **reverted** at the user's request.
- Cutting the gun audio into single shots, or seeking within it: sounded bad.
- **Grenades** (item, throw on G / d-pad right, Toss animation, blast with wall check): built, then **removed** at the user's request. Files are in `_to_delete/grenade/`.
- Low-carry run with a forced gun angle plus left-hand IK: reverted. The user only wanted an analysis; the finding was that the hips tilt forward 18° and rock 12°.

## Open items / ideas
- Tidy-up still awaiting the user's OK: the stray "jack" object at z≈80 in the scene, `human_animations.fbx`, `Assets/Screenshots`, TutorialInfo/Readme, `Editor/JackPlaygroundBuilder.cs` (dangerous: rebuilds the controller), `Assets/_tmpcheck`, `CameraRig/FollowCamera.cs`, and the old unused idle.
- The pistol has no reload animation or aim. No explosion sound exists. `Animations/Quaternius` still holds a license txt and setup png (ask before removing).
- Vehicles, not done yet: Jack sits hidden (no sitting or entry animation), no door opening (user: maybe later), no explosion sound, no running people over, no kill plane if a car leaves the floor, a flipped car stays flipped, no car respawn, gamepad and keyboard driving untested in Play mode (touch was tested).
- Next work: see **Build phases** above. Also still open: hit-direction marker, melee (sword on gamepad West is half-built), cover/crouch.
- Recommended process: Git with LFS, a project-rules doc, testing on real devices, Cascadeur for custom animations, ProBuilder for blockouts. (Audio Mixer: done.)
- The doc "Rifle aiming system setup" describes the **reverted** two-camera system, so it's outdated.
