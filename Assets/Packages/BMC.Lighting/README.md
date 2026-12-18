# BMC Lighting 1.0.0

Pixel lighting and sprite shaders moved into the package. Existing shader and subgraph GUIDs are preserved. Apply the consumer migration with the package dependency so each GUID has one owner.

The consumer owns light-source eligibility, art and save state. ILightSourceProvider supplies the live light and glow rules. DayClockMath computes the clock state without changing game save keys.
