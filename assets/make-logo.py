#!/usr/bin/env python3
"""Writes assets/logo.svg: a steaming bowl of golden dashi on a kombu-green
tile. The steam forms a dashboard gauge, and its needle is a chopstick
dipped in the broth.

    python3 assets/make-logo.py            # writes assets/logo.svg
    python3 assets/make-logo.py out.svg

Render it with ImageMagick to check it at the sizes it is used at:

    magick -background none -density 384 assets/logo.svg -resize 256x256 logo-256.png
"""

import math
import sys
from pathlib import Path

CX, CY = 128.0, 150.0  # gauge centre: the middle of the broth
GAUGE_R = 80.0
NEEDLE_DEG = 46.0  # from straight up, clockwise positive: up and to the right


def polar(radius, degrees_from_up, cx=CX, cy=CY):
    a = math.radians(degrees_from_up)
    return cx + radius * math.sin(a), cy - radius * math.cos(a)


def arc(radius, start, end):
    x1, y1 = polar(radius, start)
    x2, y2 = polar(radius, end)
    large = 1 if abs(end - start) > 180 else 0
    sweep = 1 if end > start else 0
    return f"M{x1:.1f} {y1:.1f} A{radius:.0f} {radius:.0f} 0 {large} {sweep} {x2:.1f} {y2:.1f}"


def steam_gauge():
    parts = []
    # The dial: three puffy bands of steam, cool to warm.
    # Each band is a row of puffs: round dashes of zero length.
    zones = [(-80, -32, "#FFFFFF", 0.5), (-22, 22, "#FFFFFF", 0.7), (32, 80, "#FFD66B", 0.95)]
    for start, end, color, opacity in zones:
        parts.append(
            f'<path d="{arc(GAUGE_R, start, end)}" fill="none" stroke="{color}" '
            f'stroke-width="16" stroke-linecap="round" stroke-dasharray="0 19" '
            f'opacity="{opacity}" filter="url(#steam)"/>'
        )
    # Ticks inside the dial.
    for deg in range(-80, 81, 20):
        x1, y1 = polar(GAUGE_R - 16, deg)
        x2, y2 = polar(GAUGE_R - 24 if deg % 40 == 0 else GAUGE_R - 21, deg)
        parts.append(
            f'<line x1="{x1:.1f}" y1="{y1:.1f}" x2="{x2:.1f}" y2="{y2:.1f}" '
            f'stroke="#FFFFFF" stroke-width="{3 if deg % 40 == 0 else 2}" '
            f'stroke-linecap="round" opacity="0.7"/>'
        )
    # Little wisps rising off the top of the dial.
    for dx, height, opacity in [(-22, 18, 0.35), (4, 24, 0.45), (30, 16, 0.3)]:
        x, y = polar(GAUGE_R + 10, dx * 1.4)
        parts.append(
            f'<path d="M{x:.1f} {y:.1f} c-5 -{height / 3:.1f} 5 -{height * 2 / 3:.1f} 0 -{height:.1f}" '
            f'fill="none" stroke="#FFFFFF" stroke-width="3" stroke-linecap="round" opacity="{opacity}"/>'
        )
    return "\n  ".join(parts)


def chopstick():
    # A tapered stick from below the broth surface out to the dial.
    base_r, tip_r = -16.0, GAUGE_R - 14
    bx, by = polar(base_r, NEEDLE_DEG)
    tx, ty = polar(tip_r, NEEDLE_DEG)
    nx, ny = math.cos(math.radians(NEEDLE_DEG)), math.sin(math.radians(NEEDLE_DEG))
    wide, narrow = 5.0, 2.0
    points = [
        (bx + nx * wide, by + ny * wide),
        (tx + nx * narrow, ty + ny * narrow),
        (tx - nx * narrow, ty - ny * narrow),
        (bx - nx * wide, by - ny * wide),
    ]
    d = "M" + " L".join(f"{x:.1f} {y:.1f}" for x, y in points) + " Z"
    hx, hy = polar(tip_r - 30, NEEDLE_DEG)
    return (
        f'<path d="{d}" fill="url(#wood)" stroke="#8A5A2B" stroke-width="0.8" stroke-linejoin="round"/>\n'
        f'  <line x1="{bx:.1f}" y1="{by:.1f}" x2="{hx:.1f}" y2="{hy:.1f}" stroke="#FFF3DA" '
        f'stroke-width="1.2" stroke-linecap="round" opacity="0.7"/>'
    )


def bonito(x, y, rotation, scale=1.0):
    # A shaving of katsuobushi: a thin, wavy, translucent pink-beige ribbon.
    return (
        f'<g transform="translate({x} {y}) rotate({rotation}) scale({scale})">'
        '<path d="M-11 0 C-7 -4 -3 3 1 -1 C4 -4 8 0 11 -3 L10 1 C7 4 4 0 1 3 C-3 6 -7 1 -11 4 Z" '
        'fill="url(#flake)" opacity="0.95"/>'
        '<path d="M-9 1 C-6 -2 -3 3 0 0" fill="none" stroke="#FFF4EC" stroke-width="0.9" opacity="0.8"/>'
        "</g>"
    )


SVG = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256" role="img" aria-labelledby="title">
  <title id="title">Dashi: a steaming bowl of golden dashi whose steam is a gauge, with a chopstick for a needle</title>
  <defs>
    <linearGradient id="tile" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="#3D7F5F"/>
      <stop offset="0.55" stop-color="#22573F"/>
      <stop offset="1" stop-color="#0F3324"/>
    </linearGradient>
    <radialGradient id="gloss" cx="0.3" cy="0.12" r="0.75">
      <stop offset="0" stop-color="#FFFFFF" stop-opacity="0.32"/>
      <stop offset="0.6" stop-color="#FFFFFF" stop-opacity="0.04"/>
      <stop offset="1" stop-color="#FFFFFF" stop-opacity="0"/>
    </radialGradient>
    <linearGradient id="bowl" x1="0" y1="0" x2="0.35" y2="1">
      <stop offset="0" stop-color="#FFFFFF"/>
      <stop offset="0.6" stop-color="#EEF1EA"/>
      <stop offset="1" stop-color="#C5CFC3"/>
    </linearGradient>
    <linearGradient id="band" x1="0" y1="0" x2="1" y2="0">
      <stop offset="0" stop-color="#2B4A7E"/>
      <stop offset="0.5" stop-color="#3D63A3"/>
      <stop offset="1" stop-color="#22406E"/>
    </linearGradient>
    <radialGradient id="broth" cx="0.42" cy="0.35" r="0.8">
      <stop offset="0" stop-color="#FFE08A"/>
      <stop offset="0.5" stop-color="#F2B640"/>
      <stop offset="1" stop-color="#C98517"/>
    </radialGradient>
    <linearGradient id="kombu" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="#4E6B3A"/>
      <stop offset="1" stop-color="#22341C"/>
    </linearGradient>
    <linearGradient id="flake" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="#F8D8C0"/>
      <stop offset="1" stop-color="#D99A7A"/>
    </linearGradient>
    <linearGradient id="wood" x1="0" y1="0" x2="1" y2="0">
      <stop offset="0" stop-color="#F3D6A4"/>
      <stop offset="1" stop-color="#C9955A"/>
    </linearGradient>
    <radialGradient id="pivot" cx="0.35" cy="0.35" r="0.7">
      <stop offset="0" stop-color="#FFF1C9"/>
      <stop offset="1" stop-color="#D8962A"/>
    </radialGradient>
    <filter id="steam" filterUnits="userSpaceOnUse" x="0" y="0" width="256" height="256">
      <feGaussianBlur stdDeviation="1.3"/>
    </filter>
    <filter id="blur-shadow" x="-20%" y="-50%" width="140%" height="200%">
      <feGaussianBlur stdDeviation="4"/>
    </filter>
    <clipPath id="broth-surface">
      <ellipse cx="128" cy="152" rx="76" ry="15"/>
    </clipPath>
  </defs>

  <!-- Tile, kombu green -->
  <rect x="8" y="8" width="240" height="240" rx="56" fill="url(#tile)"/>
  <rect x="8" y="8" width="240" height="240" rx="56" fill="url(#gloss)"/>
  <circle cx="214" cy="60" r="2.2" fill="#BFE8CF" opacity="0.4"/>
  <circle cx="40" cy="98" r="1.6" fill="#BFE8CF" opacity="0.35"/>
  <circle cx="222" cy="190" r="1.8" fill="#BFE8CF" opacity="0.3"/>

  <!-- Steam: a gauge -->
  {gauge}

  <!-- Shadow and back rim of the bowl -->
  <ellipse cx="128" cy="236" rx="62" ry="7" fill="#03140C" opacity="0.5" filter="url(#blur-shadow)"/>
  <ellipse cx="128" cy="150" rx="86" ry="20" fill="#F7F9F5" stroke="#B8C4B6" stroke-width="1.5"/>

  <!-- Broth, with a strip of kombu and bonito flakes -->
  <ellipse cx="128" cy="152" rx="76" ry="15" fill="url(#broth)"/>
  <g clip-path="url(#broth-surface)">
    <ellipse cx="150" cy="147" rx="26" ry="3.5" fill="#FFFFFF" opacity="0.45"/>
    <ellipse cx="96" cy="157" rx="10" ry="2" fill="#FFF3C4" opacity="0.6"/>
    <path d="M70 156 C82 148 92 160 104 152 C112 147 118 152 122 150 L124 156 C118 158 112 154 104 159 C92 166 82 154 72 161 Z" fill="url(#kombu)"/>
    <path d="M76 155 C84 151 92 157 100 153" fill="none" stroke="#8FB273" stroke-width="1.2" opacity="0.7"/>
  </g>
  {flakes}

  <!-- The needle: a chopstick, pivoting in the broth -->
  {needle}
  <circle cx="{cx}" cy="{cy}" r="6" fill="url(#pivot)" stroke="#A8701E" stroke-width="1"/>

  <!-- Front of the bowl, with an indigo band -->
  <path d="M42 150 C44 192 78 222 128 222 C178 222 212 192 214 150 A86 20 0 0 1 42 150 Z" fill="url(#bowl)" stroke="#B8C4B6" stroke-width="1.5" stroke-linejoin="round"/>
  <path d="M47 171 C70 182 186 182 209 171 L206 181 C182 192 74 192 50 181 Z" fill="url(#band)"/>
  <path d="M64 175.5 l5 4 l5 -4 M96 179 l5 4 l5 -4 M150 179 l5 4 l5 -4 M182 175.5 l5 4 l5 -4" fill="none" stroke="#9FB8E6" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round"/>
  <path d="M56 160 C60 185 84 206 112 212" fill="none" stroke="#FFFFFF" stroke-width="3" stroke-linecap="round" opacity="0.9"/>
  <path d="M104 222 L106 230 C110 233 146 233 150 230 L152 222 Z" fill="#D9E0D6" stroke="#B8C4B6" stroke-width="1.2" stroke-linejoin="round"/>
</svg>
"""


def main():
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).with_name("logo.svg")
    flakes = "\n  ".join(
        [bonito(166, 153, -14, 1.35), bonito(186, 149, 22, 1.1), bonito(146, 160, 10, 1.0)]
    )
    out.write_text(
        SVG.replace("{gauge}", steam_gauge())
        .replace("{flakes}", flakes)
        .replace("{needle}", chopstick())
        .replace("{cx}", f"{CX:.0f}")
        .replace("{cy}", f"{CY:.0f}")
    )
    print(f"Wrote {out}")


if __name__ == "__main__":
    main()
