# Office crew portrait direction

`office-women-style-reference.png` is the approved visual-direction sheet generated with the
built-in image generation tool on 2026-12-19. The high-resolution transparent source parts in
`OfficeV1Parts` were generated from that sheet using the same style and alignment constraints.
`tools/Compose-CrewPortraitAssets.ps1` only normalizes those PNGs to 512×512 and composes the
runtime assets; it does not redraw them. Existing runtime filenames, GUIDs, and Addressables
addresses stay stable when the art is replaced.

## Generation prompt

Create eight distinct original adult women as office crew members in a clean 4×2 roster. Use an
ultra-minimal absurdist gag-cartoon language with very thick black outlines, flat limited colors,
large simple hair silhouettes, tiny eyes and mouths, deadpan workplace-comedy expressions, and
economical shapes. Every character wears a professional suit from one coherent corporate uniform
family. Vary hair, face width, brows, glasses, mole or freckles, lapels, shirts, ties, ribbons,
turtlenecks, and muted department accents. Keep every portrait front-facing with the same square
crop, eye line, face center, and shoulder height so it can be decomposed into modular layers. Use a
warm off-white board, navy or charcoal suits, and restrained coral, teal, ochre, burgundy, and
lavender accents. No names, logos, existing characters, watermark, photorealism, 3D, dramatic pose,
or sexualization.

## Production-part prompt

Each file in `OfficeV1Parts` used the approved roster as an image reference and this shared
instruction: create one isolated transparent PNG component for a modular adult-woman office
portrait; preserve the roster's ultra-minimal rounded gag-cartoon style, thick dark-brown linework,
flat muted colors, square canvas, fixed front-facing alignment, and exact face landmarks; include
no text, background, or unrelated body parts. Individual prompts then requested one face base,
four suits, eight hair silhouettes, four eyes, four brows, four mouths, glasses/mole/freckles, and
three under-eye status overlays. Blank variants are created by the compositor.

