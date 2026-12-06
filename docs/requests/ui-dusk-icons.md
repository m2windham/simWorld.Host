# UI dusk round: icon requests (2026-12-06)

**From:** host, UI dusk lane (branch `host/ui-dusk`)
**To:** the UI art lane (via the coordinator)
**Status:** Open; the host draws placeholders until these land

The new dock at the foot of the map (B3 "Nightwatch") has seven icon-and-label buttons. Until art arrives each draws
its label's initial in a faint disc. Deliver as sprites under `Assets/Art/Icons/Resources/Icons/Dock/` (any
`Resources/Icons/Dock/` folder works; `UiArt.Icon(UiArt.Dock, label)` loads them by the button's label):

| Sprite name | Button | Opens |
| --- | --- | --- |
| `People` | People | the roster (citizens, roles) |
| `Build` | Build | the build column (build, zones, edicts) |
| `Work` | Work | the work grid |
| `Research` | Research | research |
| `Letters` | Letters | letters (a count badge sits at the icon's top right) |
| `Realm` | Realm | diplomacy and trade |
| `Chronicle` | Chronicle | the chronicle and the storyteller |

Size and look: drawn at 22 x 22 reference pixels on a dark translucent card (and on the theme's accent fill when
the button is open), so a light single-colour glyph, white on transparent, 64 x 64 source, reads best; the host
tints nothing on these, so if you prefer full colour, keep it light enough for 4.5:1 on `#16120D`.
