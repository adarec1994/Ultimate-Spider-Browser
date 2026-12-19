# Ultimate Spider-Browser for Godot

Use Godot 4.7.1 .NET on Windows x64 with the .NET 8 SDK and LLVM-MinGW's x64 `clang++` on PATH. For a new checkout, build once in this directory before opening the editor.

```powershell
dotnet build SpiderBrowser.csproj
```

The build compiles the shared C++ NAL reader and pose evaluator into `SpiderNal.dll` and the world placement readers into `SpiderWorld.dll` beside the managed assembly in `.godot`. Keep the repository's `source` directory alongside `Godot`. The build needs no game installation.

## Browse and place a model

1. In the FileSystem dock, choose the game installation, its `Data` folder, or `USM.exe`. Godot remembers this setting in local editor metadata.
2. Expand `game://packs/pc`. Each `.PCPACK` opens as a read-only folder. The refresh button rescans the data and updates live instances.
3. Double-click a `.pcm` to preview it. Drag in the preview to orbit and scroll to zoom. Double-click a `.dds` to inspect a texture.
4. Drag a `.pcm` directly into the **3D** viewport. Godot places the model with its base at the drop point. To assemble world geometry at its original coordinates, enable **Use Source Pivot** in the Inspector and set the instance transform to identity.
5. Expand the character in the Scene dock. Select **Skeleton3D** to inspect bones or **AnimationPlayer** to open the populated clip list. Choose a clip and press Play or scrub the timeline. Choose **RESET** to restore the bind pose.

The browser enables **Editable Children** for a placed rig. The character's **Open Animations** Inspector button is a shortcut to its player. Playback starts paused. The player and library are rebuilt when you reopen the scene or remount the installation. Treat clips as previews. Edits to the generated tracks are temporary.

Saving the scene keeps a `game://` reference and placement settings along with the editable-children flag. Geometry, skeletons, animations, shaders, and textures are built in memory from the mounted packs. The same data needs to be available when reopening the scene. No game assets are extracted or imported.

## Venom and Carnage

The orbit preview and a fresh viewport drop show a paused idle pose. Expand **Skeleton3D** to inspect **Tongue** and the four tentacles. In **AnimationPlayer**, scrub `venidl` for Venom’s tongue or `vententa_1` for the extended tentacles. Zoom out to see the full reach. `venrun` retracts both. Carnage’s `cng_idl` and `cng_run` show his blade-shaped tendrils. **RESET** returns to the bind pose with the procedural meshes retracted.

The player drives each mesh with six control points and a profile from the NAL animation. As in the C++ preview, diameter controls thickness and visibility. The profile also retains the activity and pull channels for inspection. Each instance builds its own meshes in memory.

## NYC

Open `res://NYC.tscn` after choosing the installation. Watch Output for the NYC load status. The scene rebuilds from the mounted PCPACKs and keeps just the layer nodes, camera, sun and settings in the scene file. Use the eye icons in the Scene dock to isolate a layer. Place additional PCMs with **Use Source Pivot** to align their source coordinates with the city.

The game uses left-handed coordinates with Y up and +Z forward. Mounted positions (x, y, z) appear at (x, y, −z) in Godot. This applies to NYC and standalone models, including **Use Source Pivot**. Godot's camera, physics and editor gizmos keep their native axes. If you placed nodes manually using the old coordinates, mirror their Z positions and adjust their rotations to match. Existing custom scenes are left untouched.

Press **F6** to fly through the city. Hold the right mouse button to look around. Use **WASD** to move, **Q/E** to descend or climb, **Shift** to boost and the wheel to adjust speed. The running scene reads the directory saved by the editor or the `--usm-dir` override.

Once loading finishes, press **F** to switch between flight and walking. In walk mode, use **WASD** to move, **Shift** to run and **Space** to jump. The camera returns to flight at the water surface.

Select the **NYC** root in the Inspector to change these settings.

- **Sky** selects day, sunset, night or rain, including the corresponding skydome, material tints, wall and window lighting textures, fog color and water.
- **Detail** defaults to Automatic. Full Detail keeps the detailed architecture and prop meshes active everywhere and can be expensive. Distant forces the building proxies for inspection.
- **Detail Scale** defaults to 4. Automatic mode keeps full building detail out to 588 units. Set it to 1 for the original 147-unit transition or lower it toward 1 to reduce draw calls. The prop mesh thresholds scale with it. Small props keep a 400-unit visibility limit and larger props can remain visible out to 800 units at the default scale.
- **District Version** defaults to the base packs. Choose 1 or 2 for matching mission variants. Each district falls back to its base pack if that variant is unavailable.
- **Build Collision** is on by default. Static bodies use the district and interior meshes. Props with a matching COLL resource use its indexed triangles. Disabling collision also disables walking.

### NYC rendering and collision

The skyline uses CITY_ARENA resource type 40 and BLDG_BOX. USM.exe routines 0x535450, 0x540250 and 0x540380 select proxies using horizontal distance, landmark distance and camera height. The original group distances are 1,700 and 3,000 units, switching at a height of 50. They scale with the square root of Detail Scale.

The Sun node controls shadow direction and distance. The city shader combines the mounted lighting tables (0x4151F0 and 0x416490) with vertex colors, per-sky PCM tints (0x413850) and the fog palette (0x55DFB0). Godot supplies the shadows and atmospheric falloff. Water reads the ocean material (0x40CB70), including its height of −3, animation list, texture scale, sky and depth colors, specular lookup and shoreline mask. The water shader blends in the matching water_*.dat texture and reflects visible opaque geometry using screen depth. Reflections fade at the screen edges.

COLL leaf records point to indexed triangle lists (0x57AFC0 and 0x5CA780). The loader shares each decoded shape across its placements, independently of visual LOD. Walking uses Godot gravity at 9.8 units/s², matching the default acceleration in 0x4DFCC0. The camera controls and jump speed are preview settings. Traffic, missions and gameplay physics are outside the city browser.

## How clips and materials are resolved

The reader checks each PCANIM's skeleton table, preferring the character's pack. It uses the C++ rig compatibility check for variants and looks for a companion pack when necessary. Character and generic poses use the C++ evaluator. Pedestrians use their compact 21-bone layout. The loader converts the resulting matrices into local position and rotation tracks at 30 fps. The player's default library includes matching cutscene tracks from the local pack. Cutscene motion starts relative to the drop position.

PCM surfaces use the C++ preview's texture and vertex colors, person tint, directional light, view-space ink map, transparency and blend rules. Standalone water previews use animated waves, UV scroll and Fresnel shading.

## Current scope

The browser dock runs in the Godot editor. Standalone PCM previews use the primary mesh, except for modular pedestrians where it combines one complete high-detail outfit. Standalone model previews use the first frame of image lists. Effect meshes without their own compatible rig load without a player. The scene loader reads character motion from cutscenes. Cutscene cameras, audio and scripted events are not assembled.

To select a different installation at startup, append `-- --usm-dir "path/to/Ultimate Spider-Man"` to the Godot editor command line.
