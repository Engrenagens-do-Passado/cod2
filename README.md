# Cod2 · Carentan

Open `Abrir.cmd` on Windows with .NET 9 Desktop x64 and a Direct3D 9 Shader Model 3 adapter. The local distribution lives under `private/app` and `private/level`. The latter contains the map manifest and its HELE models and textures. Both directories and the reference frame are private.

Press F for capsule physics and Space to jump from support. WASD moves horizontally. In free camera mode Q and E descend and ascend and Shift accelerates. The arrows turn and tilt, R resets the pose and Escape exits. Only the active window receives controls.

## Motion references

CoD2MP_s.exe, SHA-256 0bdee00f355e40ba85add028c2e6a6de6f5be3d2bbfeb6a5283427e4e2618c87. Registration in sub_4f5060 and sub_5297a0. Carentan worldspawn in iw_03.iwd has no gravity override. The fallback in sub_50b360 at 0x57ae34 is 800. The player update sub_4faa20 copies gravity and speed. The ground path sub_50fdc0 uses sub_50f670 for speed and sub_529ca0 for jump gating. The initial jump uses sub_529ab0. The slowdown branch calls sub_529a70. The velocity average is in sub_529f20 with 0.5 at 0x582f20.

The unmodified targets use 190 inches/s forward, a 0.7 reverse factor and a 0.8 lateral factor. The first launch uses sqrt(2 × 800 × 39) inches/s. The path uses 0.0254 × (sqrt(2 × 800 × 39) t − 400 t²) metres at t seconds. The profile samples at 120 Hz for validation. The 500 ms interval and rising edge are included in the desktop controls. The tests exclude repeated-jump slowdown, ladders, stance, weapons and custom server settings.

These are native routines with no recovered class names. The reference file `motion-check.json` holds a derived flat-ground jump trajectory. Original gameplay recordings are still needed to assess fidelity. Capsule dimensions remain approximate.

### Ground and air movement

In `CoD2MP_s.exe`, `sub_4b7a10` and `sub_4f5060` register friction and stop speed. `sub_4f7f50` initializes standing height code 60. `sub_50fdc0` selects 9/s when standing (12/s crouched, 19/s prone), then uses `sub_50f170` for drag and `sub_50f3c0` for acceleration. The air path runs through `sub_50fc80`, `sub_50f5c0` and `sub_50f3c0`. The 50 inches/s threshold in `sub_50f360` exceeds the ordinary per-tick increment of 14.25 inches/s at 120 Hz.

Ground drag removes `max(speed, 100) × 5.5 × dt` inches/s, stopping at zero. Speeds below 1 inch/s are cleared. Acceleration along the command is capped by both the remaining projected speed deficit and `max(target, 100) × 9 × dt`. In the air the profile uses 1/s, a 190 inches/s full target in every direction and zero drag. No matching override was found in the local Carentan scripts and configs inspected. Live settings, landing penalties, ladders and special movement states remain unverified.

The shared C# motor reads the settings from `scene.json`. The 46 checkpoints in `ground-check.json` cover five consecutive one-second commands on level ground (forward, release, forward, reverse, release). Position and speed tolerances are 0.001 m and 0.001 m/s. Air steering and slopes need separate reference traces.

### Running the scene

`Abrir.cmd` passes the project’s `scene.json` as an explicit profile. Edit its Physics section and relaunch to change the capsule without rebuilding. NonSolid selects surfaces excluded from the contact mesh independently of rendering. This uses visible level geometry as an approximation to the original collision data. See [the plugin documentation](../helengine.plugins/helengine.character.runtime/README.md). Use `--test-physics new.png --scene scene.json` after the level path to check the initial camera, grounding and movement with the supplied profile.

This is an exploratory scene in Helengine Core. The camera uses an approximate scale and an initial view chosen for inspection. Lighting is unlit with a solid sky. Geometry is limited to static level surfaces. Gameplay rules, weapons, multiplayer and campaign logic are pending. The C# desktop host is separate from the native C++ game build.

The project shares the desktop host in `../demake-harness/src/WindowsScene`. See [Windows conversion](../demake-harness/src/StaticMeshConversion/Windows.md) for the private level build with profile `cod2`, engine dependencies and verification. The executable takes the absolute directory of this edition's level as its first argument. Add `--capture new.png` for the offscreen camera regression.
