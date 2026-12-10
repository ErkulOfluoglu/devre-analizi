"""
Logo dosyalarını üretir ("Osiloskop" logosu): osiloskop ekranında bir tarama izi,
klasik fosfor yeşili. Çizimin kaynağı iki SVG dosyasıdır:

    assets/logo.svg         48 px ve üstü (ızgaralı)
    assets/logo-small.svg   32 px ve altı (ızgarasız, kalın çizgiler; 16 px'te de seçilsin)

    python tools/make_icons.py

Üretilenler:
    assets/logo-1024.png, assets/logo-256.png      (README, kurulum)
    CircuitAnalyzer.WPF/Assets/app.ico               (16…256 px, Windows ikonu)
    CircuitAnalyzer.WPF/Assets/logo-128.png          (uygulama içi: başlık, tanıtım, baskı)

Kenarlar yumuşak olsun diye küçük boyutlar büyük çizilip küçültülür.
Gereken paketler: Pillow ve resvg-py (pip install resvg-py).
"""

import io
from pathlib import Path

import resvg_py
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
SVG_FULL = ROOT / "assets" / "logo.svg"
SVG_SMALL = ROOT / "assets" / "logo-small.svg"

ICO_SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]


def render(px: int) -> Image.Image:
    svg = SVG_SMALL if px <= 32 else SVG_FULL
    big = max(px, 512)  # küçük boyutlar 512'de çizilip küçültülür
    png = bytes(resvg_py.svg_to_bytes(svg_path=str(svg), width=big, height=big))
    img = Image.open(io.BytesIO(png)).convert("RGBA")
    return img if big == px else img.resize((px, px), Image.Resampling.LANCZOS)


def main():
    wpf_assets = ROOT / "CircuitAnalyzer.WPF" / "Assets"
    wpf_assets.mkdir(exist_ok=True)

    render(1024).save(ROOT / "assets" / "logo-1024.png")
    render(256).save(ROOT / "assets" / "logo-256.png")
    render(128).save(wpf_assets / "logo-128.png")

    images = [render(s) for s in ICO_SIZES]
    images[-1].save(wpf_assets / "app.ico", format="ICO",
                    sizes=[(s, s) for s in ICO_SIZES], append_images=images[:-1])
    print("Üretildi:", ", ".join(str(p.relative_to(ROOT)) for p in [
        ROOT / "assets" / "logo-1024.png", ROOT / "assets" / "logo-256.png",
        wpf_assets / "logo-128.png", wpf_assets / "app.ico"]))


if __name__ == "__main__":
    main()
