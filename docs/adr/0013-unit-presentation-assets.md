# Keep unit presentation assets separate from match definitions

The same catalog drives both the spectator and simulation-only batch matches. A visual definition keyed by stable Unit ID lets a designer replace an editor-generated mesh with an externally refined one without changing a unit's rules or pulling art into the batch runner. Default to automated generation in the Unity editor so a designer can review and revise the roster without hand modeling.

## Consequences

- The presentation definition owns mesh variants, materials, seat masks, moving parts, motion parameters, effect markers, visual bounds and wreckage. The simulation owns movement, clearance, height and match outcomes. Changing visual bounds cannot change occupancy.
- Generate Linebacker (111), Dart (214) and Lobe Guard (311) in Unity without Blender. Use external refinement later only when it improves an asset or saves production work. Store the resulting Unity-ready assets so importing the project, building, playing and batch simulation never require Blender.
- Use a separate [editor preview](../art-bible.md#37-unit-art-preview) that reads the same visual definitions as the spectator. Build the first three models before generalizing their controls. Only expose parameters that support a demonstrated art decision.
- Use shared action states and faction-specific visual implementations. Follow [ADR-0009](0009-tactical-roles-and-attack-forms.md) when representing simultaneous actions and [ADR-0011](0011-team-view-information-boundary.md) when choosing what to display.
- Validate the [three representative units](../art-bible.md#43-visual-prototype-checks) before expanding to the roster. Changing a model should leave the same-seed simulation digest unchanged.
