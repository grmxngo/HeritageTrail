"""Rebuild the first-paint variable fonts. Install fonttools[woff] first."""
from pathlib import Path
from fontTools import subset

root = Path(__file__).resolve().parents[2] / "shared" / "brand" / "fonts"
for name in ["manrope", "newsreader", "newsreader-italic"]:
    subset.main([str(root / (name + ".woff2")), "--flavor=woff2",
                 "--unicodes=U+0000-017F,U+1E00-1EFF,U+2000-206F,U+20AC,U+2122,U+2190-2199",
                 "--output-file=" + str(root / (name + "-latin.woff2"))])
