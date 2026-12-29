"""Renders stowage.ico, stowage-1024.png and the images of the MSIX package from the SVG sources.

Needs Pillow, Playwright and Microsoft Edge. Run it after changing one of the SVG files.
"""
import base64
import io
from pathlib import Path

from PIL import Image
from playwright.sync_api import sync_playwright

ASSETS = Path(__file__).parent
MAIN = ASSETS.parent / "stowage.svg"
SMALL = ASSETS / "stowage-small.svg"
PACKAGE = ASSETS.parent / "src" / "Stowage.Package" / "Images"
ICO_SIZES = {16: SMALL, 20: SMALL, 24: SMALL, 32: MAIN, 40: MAIN, 48: MAIN, 64: MAIN, 128: MAIN, 256: MAIN}

SCALES = (100, 125, 150, 200, 400)
# Name, size at 100 %, and how much of it the icon takes.
PACKAGE_IMAGES = (("Square44x44Logo", 44, 1), ("Square150x150Logo", 150, 0.6), ("StoreLogo", 50, 1))
# Windows shows these in the taskbar and in lists. Without the "unplated" ones, it would add a colored square.
TARGET_SIZES = (16, 20, 24, 32, 48, 256)
FORMS = ("", "_altform-unplated", "_altform-lightunplated")


def render(browser, source: Path, size: int) -> Image.Image:
    data = base64.b64encode(source.read_bytes()).decode()
    page = browser.new_page(viewport={"width": size, "height": size})
    page.set_content(
        f'<style>body{{margin:0}}img{{display:block}}</style>'
        f'<img src="data:image/svg+xml;base64,{data}" width="{size}" height="{size}">')
    png = page.screenshot(omit_background=True)
    page.close()
    return Image.open(io.BytesIO(png)).convert("RGBA")


with sync_playwright() as playwright:
    browser = playwright.chromium.launch(channel="msedge")
    render(browser, MAIN, 1024).save(ASSETS / "stowage-1024.png")
    frames = [render(browser, source, size) for size, source in ICO_SIZES.items()]
    for name, size, share in PACKAGE_IMAGES:
        for scale in SCALES:
            full = int(size * scale / 100 + 0.5)
            icon = render(browser, MAIN, round(full * share))
            image = Image.new("RGBA", (full, full))
            image.paste(icon, ((full - icon.width) // 2, (full - icon.height) // 2))
            image.save(PACKAGE / f"{name}.scale-{scale}.png", optimize=True)
    for size in TARGET_SIZES:
        icon = render(browser, ICO_SIZES[size], size)
        for form in FORMS:
            icon.save(PACKAGE / f"Square44x44Logo.targetsize-{size}{form}.png", optimize=True)
    browser.close()

frames[-1].save(
    ASSETS / "stowage.ico",
    append_images=frames[:-1],
    sizes=[frame.size for frame in frames])
