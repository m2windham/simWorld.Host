"""
Rebuilds every piece of 2D art and the review contact sheets. From the repository root, at low priority:

    cmd /c start "" /belownormal /b /wait uv run --with pillow --with numpy python tools/art2d/make_all.py
"""

import frames
import icons
import sheets
import terrain

if __name__ == "__main__":
    frames.make_all()
    print(len(icons.make_all()), "icons")
    terrain.make_all()
    for sheet in (sheets.frames_sheet(), sheets.icons_sheet(), sheets.terrain_sheet()):
        print(sheet)
