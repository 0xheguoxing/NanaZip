"""Regenerate the sparse package logos from the multi-size NanaZip icon.

The ICO ships 16/20/24/32/40/48/64/256 pixels; taking the 256px frame instead of
upscaling the 64px PNG keeps the Start menu / taskbar logo crisp.
"""

from pathlib import Path

from PIL import Image

repo = Path(r"D:\app\build_all_app\NanaZip")
source = repo / "Assets" / "NanaZip.ico"
target_dir = repo / "NanaZip.WinUI.Shell" / "Identity" / "Assets"
target_dir.mkdir(parents=True, exist_ok=True)

# 取 ICO 里最大的那一帧作为母版
largest = None
with Image.open(source) as icon:
    for frame in range(getattr(icon, "n_frames", 1)):
        icon.seek(frame)
        candidate = icon.convert("RGBA")
        if largest is None or candidate.width > largest.width:
            largest = candidate.copy()

print(f"source: {source} master={largest.width}x{largest.height}")

for size, name in ((44, "PackageLogo44.png"), (150, "PackageLogo150.png"), (50, "PackageLogo.png")):
    resized = largest.resize((size, size), Image.LANCZOS)
    destination = target_dir / name
    resized.save(destination, format="PNG", optimize=True)
    print(f"wrote {destination.name} {size}x{size} ({destination.stat().st_size} bytes)")