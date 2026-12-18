"""Regenerate the sparse package logos from the real NanaZip icon.

The MSIX identity needs PNG logos (44px / 150px). We reuse the shipped
NanaZip.png and upscale it with a high-quality filter, keeping transparency.
"""

from pathlib import Path

from PIL import Image

repo = Path(r"D:\app\build_all_app\NanaZip")
source = repo / "Assets" / "NanaZip.png"
target_dir = repo / "NanaZip.WinUI.Shell" / "Identity" / "Assets"
target_dir.mkdir(parents=True, exist_ok=True)

image = Image.open(source).convert("RGBA")
print(f"source: {source} size={image.size}")

for size, name in ((44, "PackageLogo44.png"), (150, "PackageLogo150.png"), (50, "PackageLogo.png")):
    resized = image.resize((size, size), Image.LANCZOS)
    destination = target_dir / name
    resized.save(destination, format="PNG", optimize=True)
    print(f"wrote {destination.name} {size}x{size} ({destination.stat().st_size} bytes)")