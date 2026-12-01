"""Build 208 x 104 Haneda plates from the checked-in artwork and selection table."""

import csv
from argparse import ArgumentParser
from pathlib import Path

from PIL import Image, ImageChops, ImageColor, ImageDraw, ImageOps


HERE = Path(__file__).resolve().parent
SIZE = (208, 104)  # Four pixels per layout unit in both flight-number slots.
SAFE = (194, 90)


def make_plate(row):
    with Image.open(HERE / row["Artwork"]) as source:
        artwork = source.convert("RGBA")
    artwork = artwork.crop(artwork.getchannel("A").getbbox())
    field = row["Background"]
    base = Image.new("RGBA", artwork.size, "white" if field == "auto" else field)
    base.alpha_composite(artwork)
    image = base.convert("RGB")
    if row["Layout"] == "field":
        # These airport originals have artwork on a printed or graduated field.
        # Fill the unused space from the edge without stretching the signature.
        fitted = ImageOps.contain(image, SIZE, Image.Resampling.LANCZOS)
        x = (SIZE[0] - fitted.width) // 2
        y = (SIZE[1] - fitted.height) // 2
        w, h = fitted.size
        canvas = Image.new("RGB", SIZE)
        # A contain fit fills one axis, so only the margins on the other axis are nonempty.
        for strip, margin in [
            ((0, 0, 1, h), (0, 0, x, h)),
            ((w - 1, 0, w, h), (x + w, 0, SIZE[0], h)),
            ((0, 0, w, 1), (0, 0, w, y)),
            ((0, h - 1, w, h), (0, y + h, w, SIZE[1])),
        ]:
            mw, mh = margin[2] - margin[0], margin[3] - margin[1]
            if mw and mh:
                canvas.paste(fitted.crop(strip).resize((mw, mh)), margin[:2])
        canvas.paste(fitted, (x, y))
        return canvas

    background = image.getpixel((0, 0)) if field == "auto" else ImageColor.getrgb(field)
    diff = ImageChops.difference(image, Image.new("RGB", image.size, background))
    red, green, blue = diff.split()
    mask = ImageChops.lighter(ImageChops.lighter(red, green), blue).point(lambda p: 255 if p > 12 else 0)
    box = mask.getbbox()
    if not box:
        raise ValueError("Empty artwork for " + row["IATA"])
    # Include the antialiased outline below the trim threshold.
    l, t, r, b = box
    art = image.crop((max(0, l - 1), max(0, t - 1), min(image.width, r + 1), min(image.height, b + 1)))
    # United's horizontal signature needs at least half a globe of clear space on each side.
    safe = (176, SAFE[1]) if row["Layout"] == "half-globe" else SAFE
    art = ImageOps.contain(art, safe, Image.Resampling.LANCZOS)
    canvas = Image.new("RGB", SIZE, background)
    field_height = SIZE[1]
    if row["Layout"] == "gold-band":
        # Match China Southern's copper-gold lower stripe on the Itami gate sign.
        field_height -= 12
        canvas.paste("#be7830", (0, field_height, SIZE[0], SIZE[1]))
    canvas.paste(art, ((SIZE[0] - art.width) // 2, (field_height - art.height) // 2))
    return canvas


def main():
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="compare rebuilt pixels with all installed plates")
    parser.add_argument("--sheet", type=Path, help="write a proof at the board's native 52 x 26 layout size")
    args = parser.parse_args()
    with (HERE / "sources.tsv").open(encoding="utf-8", newline="") as stream:
        rows = list(csv.DictReader(stream, delimiter="\t"))
    codes = {row["IATA"] for row in rows}
    if len(codes) != len(rows):
        raise ValueError("Duplicate plate code")
    itami = {p.stem for p in (HERE.parent / "itami-assets" / "plates").glob("*.png")}
    with (HERE / "coverage.tsv").open(encoding="utf-8", newline="") as stream:
        required = {row["IATA"] for row in csv.DictReader(stream, delimiter="\t")}
    if (itami | required) - codes:
        raise ValueError("Missing airline selection: " + str(sorted((itami | required) - codes)))
    sheet = Image.new("RGB", (10 * 72, ((len(rows) + 9) // 10) * 51), "#2d3441") if args.sheet else None
    for index, row in enumerate(rows):
        plate = make_plate(row)
        path = HERE / (row["IATA"] + ".png")
        if args.check:
            with Image.open(path) as actual:
                if actual.size != SIZE or actual.mode != "RGB" or ImageChops.difference(actual, plate).getbbox():
                    raise ValueError("Outdated plate: " + row["IATA"])
        else:
            plate.save(path, optimize=True)
        if sheet is not None:
            x, y = index % 10 * 72 + 10, index // 10 * 51 + 3
            sheet.paste(plate.resize((52, 26), Image.Resampling.LANCZOS), (x, y))
            ImageDraw.Draw(sheet).text((x, y + 27), row["IATA"], fill="white")
    if {p.stem for p in HERE.glob("*.png")} != codes:
        raise ValueError("The embedded PNG set does not match sources.tsv")
    if sheet is not None:
        sheet.save(args.sheet)
    print(f"{len(codes)} Haneda plates, including {len(required)} audited codes.")


if __name__ == "__main__":
    main()
