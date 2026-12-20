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
four suits, eight hair designs, four paired eye sources, four paired brow sources, four mouths,
glasses/mole/freckles, and three paired under-eye status sources. The compositor splits paired
sources into independently addressable left/right PNGs and creates blank variants where required.

## Alignment and layer refinements

The 2026-12-20 refinement used the built-in image generation tool in precise-object-edit mode with
the approved sheet plus the previous part as references. The face edit removes the neck completely;
`neck-01.png` contains a short centered neck with side outlines and no lower outline, and the
compositor bakes it into each suit. Every hairstyle now uses three slots: a closed, completely
filled rear-hair mass; a solid front scalp cap plus forehead bangs and disconnected cheek-length
side locks; and an untinted
decoration layer. Rear hair has only an outer contour: it contains no transparent face hole and
never draws ears, cheeks, jaw, chin, or neck. Front/side hair may overlap the forehead and cheeks
but must not connect beneath the face or continue below the chin. The face is one fixed source and
is the only layer that defines ears, cheeks, and jaw. All hair sources use neutral white; runtime
code applies one of eight muted colors only to the matching rear and front layers. Ties and other
decorations keep their authored color.

The front scalp cap covers the fixed face's upper oval from the crown to the bang hairline and
overlaps the rear silhouette cleanly; it must not introduce a second inset crown outline.

Eye parts remain on the same 512×512 canvas, but their drawn content is enlarged by 16% and shifted
down 28 pixels from the original sources before being split at the portrait center into left and
right layers. This places the average eye center about 5% of the ear height below the ear center.
Mouth sources are shifted down 7 pixels, half of the latest 14-pixel eye adjustment. Brows,
under-eye condition marks, mole/freckle cheek decoration, and similar bilateral features follow the
same left/right rule. Mouths remain centered single layers; paired glasses remain one accessory so
their bridge alignment cannot drift.

