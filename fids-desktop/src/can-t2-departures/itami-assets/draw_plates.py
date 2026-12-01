"""Regenerate the Itami nameplates with Pillow and Windows system fonts."""

import os
import re
from argparse import ArgumentParser
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

HERE = Path(__file__).resolve().parent
OUTPUT = HERE / "plates"
ARTWORK = HERE / "artwork"
FONTS = Path(os.environ["WINDIR"]) / "Fonts"
SIZE = (704, 152)
INK = "#1a2c3c"
AIRASIA_CODES = {"AK", "FD", "QZ", "Z2"}
AIRASIA_RED = "#e22624"
PLATE_BACKGROUNDS = {
    "4O": "#212d60",
    "4R": "white",
    "4Y": "white",
    "6K": "white",
    "A2": "white",
    "BT": "#bed62f",
    "DE": "white",
    "EC": "#ff6900",
    "EI": "white",
    "EN": "white",
    "EW": "white",
    "FB": "white",
    "FH": "white",
    "FI": "white",
    "G9": "white",
    "GQ": "white",
    "H4": "white",
    "H7": "white",
    "HH": "#2a3869",
    "KK": "white",
    "NE": "white",
    "NP": "white",
    "S4": "white",
    "SM": "white",
    "T5": "white",
    "TU": "white",
    "U2": "#ff6900",
    "U5": "white",
    "UD": "white",
    "VF": "#008fff",
    "VL": "white",
    "WB": "white",
    "X3": "#c8ecfb",
    "XC": "white",
    "XQ": "white",
    "A1": "#192b43",
    "H1": "white",
    "LY": "white",
    "NQ": "white",
    "NU": "white",
    "PC": "white",
    "TN": "#003865",
    "W2": "white",
    "XM": "white",
    "6E": "#28369c",
    "6J": "#c4d600",
    "7G": "#111111",
    "7C": "#ff4f00",
    "9G": "#d52027",
    "AA": "#364a5b",
    "AC": "#161616",
    "AF": "#051039",
    "AH": "#d40905",
    "AI": "#b20d32",
    "AS": "#01426a",
    "AT": "#c10831",
    "B6": "#000063",
    "BA": "#005caa",
    "BC": "#052981",
    "BS": "#18365a",
    "CI": "#0a2146",
    "CX": "#005d63",
    "DT": "#861727",
    "DV": "#284587",
    "EK": "#d91e25",
    "FV": "#d0112b",
    "FW": "#d40f7d",
    "GT": "#01408f",
    "HY": "#0e184f",
    "ID": "#9d1b45",
    "IJ": "#ebf7f4",
    "JU": "#0e2040",
    "K6": "#0057a4",
    "KC": "#172349",
    "KE": "#67bae7",
    "KL": "#0077ce",
    "KN": "#0e216d",
    "KU": "#1c2a5b",
    "LH": "#05164d",
    "LJ": "#bdd601",
    "OD": "#9d1b45",
    "PX": "#761642",
    "QF": "#e40000",
    "QR": "#662046",
    "QV": "#133c73",
    "SG": "#c51b31",
    "SK": "#ffffff",
    "SL": "#dc2926",
    "SQ": "#232e63",
    "SV": "#0a6937",
    "TC": "#ffffff",
    "TG": "#3d196e",
    "TK": "#19171c",
    "UA": "#1414d2",
    "UO": "#6328b8",
    "VN": "#005878",
    "WE": "#152344",
    "ZE": "#d91f2a",
}

def compose_art(canvas, image, box):
    left, top, width, height = box
    scale = min(width / image.width, height / image.height)
    image = image.resize((round(image.width * scale), round(image.height * scale)),
                         Image.Resampling.LANCZOS)
    canvas.alpha_composite(image, (left + (width - image.width) // 2, top + (height - image.height) // 2))


def text(canvas, label, face, size, center_y, max_width):
    draw = ImageDraw.Draw(canvas)
    font = ImageFont.truetype(str(FONTS / face), size)
    width = draw.textlength(label, font=font)
    if width > max_width:
        font = ImageFont.truetype(str(FONTS / face), int(size * max_width / width))
    bounds = draw.textbbox((0, 0), label, font=font)
    x = (SIZE[0] - (bounds[2] - bounds[0])) / 2
    y = center_y - (bounds[3] - bounds[1]) / 2
    draw.text((x - bounds[0], y - bounds[1]), label, fill=INK, font=font)



def extend_side_bands(image):
    # The Juneyao artwork already contains two colored bands. Continue their
    # solid edges across the space left by the aspect-ratio-preserving fit.
    image = image.crop((2, 2, image.width - 2, image.height - 2))
    width = round(image.width * SIZE[1] / image.height)
    image = image.resize((width, SIZE[1]), Image.Resampling.LANCZOS)
    left = (SIZE[0] - width) // 2
    middle = SIZE[1] // 2
    canvas = Image.new("RGBA", SIZE, image.getpixel((0, middle)))
    canvas.paste(image.getpixel((width - 1, middle)), (left + width, 0, SIZE[0], SIZE[1]))
    # The artwork sits five pixels below the center of the 152-pixel plate.
    lift = 5
    bottom_edge = image.crop((0, SIZE[1] - 1, width, SIZE[1]))
    canvas.alpha_composite(bottom_edge.resize((width, lift)), (left, SIZE[1] - lift))
    canvas.alpha_composite(image, (left, -lift))
    return canvas


def singapore_reverse(image):
    # Reverse the navy wordmark to white while keeping the gold artwork.
    result = Image.new("RGBA", image.size)
    result.putdata([(255, 255, 255, a) if b > max(r, g) else (r, g, b, a)
                    for r, g, b, a in image.getdata()])
    return result


def reverse_to_white(image):
    white = Image.new("RGBA", image.size, "white")
    white.putalpha(image.getchannel("A"))
    return white


def skymark_reverse(image):
    # Remove the white matte, reverse the navy wordmark, and retain the yellow star.
    result = Image.new("RGBA", image.size)
    result.putdata([
        (*((255, 255, 255) if b >= r else (255, 211, 0)),
         min(a, max(0, round((252 - min(r, g, b)) * 255 / 247))))
        for r, g, b, a in image.getdata()
    ])
    return result


def solaseed_on_green(image):
    result = Image.new("RGBA", image.size)
    result.putdata([
        (*((255, 255, 255) if r > 170 else (52, 95, 25) if g > r + 12 else (56, 63, 49)), a)
        for r, g, _, a in image.getdata()
    ])
    return result


def airdo_plate(image):
    # Continue the official blue and yellow bands without widening the wordmark.
    image = image.crop((0, 11, image.width, image.height - 11))
    width = round(image.width * SIZE[1] / image.height)
    image = image.resize((width, SIZE[1]), Image.Resampling.LANCZOS)
    canvas = image.crop((0, 0, 1, SIZE[1])).resize(SIZE)
    canvas.alpha_composite(image, ((SIZE[0] - width) // 2, 0))
    return canvas


def china_southern_gate_plate(image):
    tail_path = HERE.parents[1] / "shared-departures" / "airline-assets" / "cz-tail.png"
    with Image.open(tail_path) as source:
        tail = source.convert("RGBA")
    # Preserve the relative sizes and spacing of the official signature.
    split = 240
    tail_left, tail_top, tail_right, tail_bottom = image.crop((0, 0, split, image.height)).getchannel("A").getbbox()
    signature = Image.new("RGBA", image.size)
    compose_art(signature, tail, (tail_left, tail_top, tail_right - tail_left, tail_bottom - tail_top))
    signature.alpha_composite(reverse_to_white(image.crop((split, 0, image.width, image.height))), (split, 0))
    signature = signature.crop(signature.getchannel("A").getbbox())

    canvas = Image.new("RGBA", SIZE, "#001d55")
    blue_height = SIZE[1] - 16
    ImageDraw.Draw(canvas).rectangle((0, blue_height, SIZE[0] - 1, SIZE[1] - 1), fill="#be7830")
    compose_art(canvas, signature, (36, 12, SIZE[0] - 72, blue_height - 24))
    return canvas


def draw_plate(primary, secondary, path):
    code = path.stem if path is not None else None
    if code in AIRASIA_CODES:
        with Image.open(ARTWORK / "FD.png") as source:
            wordmark = source.convert("RGBA")
        canvas = Image.new("RGBA", SIZE, AIRASIA_RED)
        compose_art(canvas, wordmark, (36, 7, 632, 138))
        return canvas
    if path is not None:
        variant = HERE / "color-variants" / path.name
        if variant.is_file():
            with Image.open(variant) as signature:
                signature = signature.convert("RGBA")
                canvas = Image.new("RGBA", SIZE, signature.getpixel((0, 0)))
                compose_art(canvas, signature, (36, 7, 632, 138))
                return canvas
    canvas = Image.new("RGBA", SIZE, PLATE_BACKGROUNDS.get(code, (0, 0, 0, 0)))
    if path is not None:
        with Image.open(path) as source:
            image = source.convert("RGBA")
        if code == "HO":
            return extend_side_bands(image)
        if code == "HD":
            return airdo_plate(image)
        if code == "CZ":
            return china_southern_gate_plate(image)
        if code == "FW":
            image = image.crop((0, 12, image.width, image.height - 12))
        if code == "SQ":
            image = singapore_reverse(image)
        if code in ("7G", "LH"):
            image = reverse_to_white(image)
        if code == "KE":
            wordmark = Image.new("RGBA", image.size, "#051766")
            wordmark.putalpha(image.getchannel("A"))
            image = wordmark
        if code == "BC":
            image = skymark_reverse(image)
        if code == "6J":
            image = solaseed_on_green(image)
        image = image.crop(image.getchannel("A").getbbox())
        box = (12, 7, 680, 138) if code == "MF" else (36, 7, 632, 138)
        if code == "4O":
            # Match the official banner: 118-pixel panels on a 152-pixel navy field.
            box = (0, 15, SIZE[0], 118)
        if code == "QR":
            box = (36, 18, 632, 116)
        if code == "AS":
            box = (36, 16, 632, 120)
        if code == "UA":
            # The square globe determines the minimum clear space on all four sides.
            with Image.open(HERE / "ua-reverse.png") as reverse:
                image = reverse.convert("RGBA")
            clear_space = image.height / 2
            scale = min(SIZE[0] / (image.width + 2 * clear_space), SIZE[1] / (image.height + 2 * clear_space))
            width, height = int(image.width * scale), int(image.height * scale)
            box = ((SIZE[0] - width) // 2, (SIZE[1] - height) // 2, width, height)
        compose_art(canvas, image, box)
    elif secondary:
        text(canvas, primary, "msyhbd.ttc", 65, 53, 620)
        text(canvas, secondary, "arialbd.ttf", 38, 112, 620)
    else:
        text(canvas, primary, "arialbd.ttf", 76, 76, 620)
    return canvas


def main():
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("codes", nargs="*", help="airline codes to rebuild (default: all)")
    args = parser.parse_args()
    originals = {path.stem: path for path in ARTWORK.glob("*.png")}
    originals["VZ"] = originals["VJ"]

    labels = {}
    for line in (HERE / "labels.tsv").read_text(encoding="utf-8").splitlines():
        if not line or line.startswith("#"):
            continue
        code, primary, *secondary = line.split("\t")
        if not re.fullmatch("[A-Z0-9]{2}", code) or code in labels or not primary or len(secondary) > 1:
            raise ValueError(f"Invalid nameplate row: {line}")
        labels[code] = (primary, secondary[0] if secondary else "")
    if originals.keys() - labels.keys():
        raise ValueError(f"Unmapped source artwork: {sorted(originals.keys() - labels.keys())}")
    codes = list(dict.fromkeys(code.upper() for code in args.codes)) or labels
    if set(codes) - labels.keys():
        parser.error(f"Unknown airline codes: {', '.join(sorted(set(codes) - labels.keys()))}")
    OUTPUT.mkdir(exist_ok=True)
    for code in codes:
        primary, secondary = labels[code]
        draw_plate(primary, secondary, originals.get(code)).save(OUTPUT / f"{code}.png", optimize=True)
    if AIRASIA_CODES.intersection(codes):
        # The shared square also supplies the artwork clipped to a circle at runtime.
        with Image.open(ARTWORK / "FD.png") as source:
            wordmark = source.convert("RGBA")
        square = Image.new("RGBA", (256, 256), AIRASIA_RED)
        compose_art(square, wordmark, (20, 20, 216, 216))
        shared = HERE.parents[1] / "shared-departures" / "airline-assets" / "symbols"
        square.save(shared / "AK.png", optimize=True)
    print(f"Wrote {len(codes)} Itami nameplates.")


if __name__ == "__main__":
    main()
