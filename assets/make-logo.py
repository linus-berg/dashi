#!/usr/bin/env python3
"""Writes assets/logo.svg: a bowl of golden dashi on a kombu-green tile. Its
steam rises as a dashboard gauge, warming from white to gold, and the needle
is a chopstick dipped in the broth.

    python3 assets/make-logo.py            # writes assets/logo.svg
    python3 assets/make-logo.py out.svg

Render it with ImageMagick to check it at the sizes it is used at:

    magick -background none -density 384 assets/logo.svg -resize 160x160 logo-160.png
"""

import math
import sys
from pathlib import Path

CX, CY = 128.0, 146.0  # gauge centre: the middle of the broth
GAUGE_R = 90.0  # radius of the steam band
SWEEP = 56.0  # the band runs from -SWEEP to +SWEEP degrees (0 is straight up)
NEEDLE = 32.0  # where the chopstick points


def polar(radius, degrees, cx=CX, cy=CY):
    """A point at `degrees` clockwise from straight up."""
    a = math.radians(degrees)
    return cx + radius * math.sin(a), cy - radius * math.cos(a)


def arc(radius, start, end):
    x1, y1 = polar(radius, start)
    x2, y2 = polar(radius, end)
    large = 1 if end - start > 180 else 0
    return f"M{x1:.1f} {y1:.1f} A{radius:.0f} {radius:.0f} 0 {large} 1 {x2:.1f} {y2:.1f}"


def gauge():
    track = arc(GAUGE_R, -SWEEP, SWEEP)
    value = arc(GAUGE_R, -SWEEP, NEEDLE)
    ticks = []
    for degrees in (-48, -24, 0, 24, 48):
        x1, y1 = polar(GAUGE_R + 15, degrees)
        x2, y2 = polar(GAUGE_R + 21, degrees)
        ticks.append(
            f'<line x1="{x1:.1f}" y1="{y1:.1f}" x2="{x2:.1f}" y2="{y2:.1f}"/>'
        )
    return f"""<!-- Steam, rising as a gauge: a faint track, and the part that is warm -->
  <path d="{track}" fill="none" stroke="#FFFFFF" stroke-opacity="0.22" stroke-width="17" stroke-linecap="round"/>
  <path d="{value}" fill="none" stroke="#06261A" stroke-opacity="0.25" stroke-width="17" stroke-linecap="round" transform="translate(0 2.5)"/>
  <path d="{value}" fill="none" stroke="url(#steam)" stroke-width="17" stroke-linecap="round"/>
  <path d="{arc(GAUGE_R - 4, -SWEEP + 4, NEEDLE - 4)}" fill="none" stroke="#FFFFFF" stroke-opacity="0.6" stroke-width="2.8" stroke-linecap="round"/>
  <!-- Wisps rising from the broth into the dial -->
  <path d="M94 128 C88 118 100 110 94 100" fill="none" stroke="#FFFFFF" stroke-opacity="0.38" stroke-width="4.5" stroke-linecap="round"/>
  <path d="M114 124 C108 113 120 105 114 94" fill="none" stroke="#FFFFFF" stroke-opacity="0.3" stroke-width="4" stroke-linecap="round"/>
  <g stroke="#FFFFFF" stroke-opacity="0.5" stroke-width="3" stroke-linecap="round">
    {chr(10).join("    " + t for t in ticks).strip()}
  </g>"""


def chopstick():
    base_r, tip_r = -18.0, GAUGE_R - 14
    bx, by = polar(base_r, NEEDLE)
    tx, ty = polar(tip_r, NEEDLE)
    # Unit normal to the stick, for its width.
    nx, ny = math.cos(math.radians(NEEDLE)), math.sin(math.radians(NEEDLE))
    wide, narrow = 6.0, 2.6
    d = (
        f"M{bx + nx * wide:.1f} {by + ny * wide:.1f} "
        f"L{tx + nx * narrow:.1f} {ty + ny * narrow:.1f} "
        f"A{narrow:.1f} {narrow:.1f} 0 0 0 {tx - nx * narrow:.1f} {ty - ny * narrow:.1f} "
        f"L{bx - nx * wide:.1f} {by - ny * wide:.1f} Z"
    )
    hx1, hy1 = polar(4, NEEDLE)
    hx2, hy2 = polar(tip_r - 8, NEEDLE)
    shine = (
        f"M{hx1 + nx * 2.2:.1f} {hy1 + ny * 2.2:.1f} "
        f"L{hx2 + nx * 0.8:.1f} {hy2 + ny * 0.8:.1f}"
    )
    return f"""<!-- The needle: a chopstick, dipped in the broth -->
  <path d="{d}" fill="url(#wood)" stroke="#9A6A36" stroke-width="1" stroke-linejoin="round"/>
  <path d="{shine}" fill="none" stroke="#FFF4DD" stroke-width="1.6" stroke-linecap="round" opacity="0.85"/>
  <ellipse cx="{CX + 2:.0f}" cy="{CY + 1:.0f}" rx="9" ry="2.6" fill="none" stroke="#FFE7A3" stroke-width="1.4" opacity="0.8"/>"""


def flake(x, y, rotation, scale):
    """A curl of katsuobushi: a thin, pale pink shaving."""
    return (
        f'<g transform="translate({x} {y}) rotate({rotation}) scale({scale})">'
        '<path d="M-10 1 C-7 -5 -1 -5 1 -1 C3 3 8 3 10 -2 C10 3 6 6 2 4 C-1 2 -4 1 -10 1 Z" '
        'fill="url(#flake)"/>'
        '<path d="M-7 -1 C-4 -3.5 -1.5 -3 0 -1" fill="none" stroke="#FFF6F0" stroke-width="1" '
        'stroke-linecap="round" opacity="0.9"/>'
        "</g>"
    )


SVG = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256" role="img" aria-labelledby="title">
  <title id="title">Dashi: a bowl of golden dashi whose steam rises as a gauge, with a chopstick for a needle</title>
  <defs>
    <linearGradient id="tile" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="#3E8463"/>
      <stop offset="0.55" stop-color="#245C43"/>
      <stop offset="1" stop-color="#103827"/>
    </linearGradient>
    <radialGradient id="gloss" cx="0.3" cy="0.12" r="0.75">
      <stop offset="0" stop-color="#FFFFFF" stop-opacity="0.3"/>
      <stop offset="0.6" stop-color="#FFFFFF" stop-opacity="0.04"/>
      <stop offset="1" stop-color="#FFFFFF" stop-opacity="0"/>
    </radialGradient>
    <linearGradient id="steam" gradientUnits="userSpaceOnUse" x1="52" y1="0" x2="178" y2="0">
      <stop offset="0" stop-color="#FFFFFF" stop-opacity="0.9"/>
      <stop offset="0.45" stop-color="#FFF1C7"/>
      <stop offset="1" stop-color="#F5B43C"/>
    </linearGradient>
    <linearGradient id="bowl" x1="0" y1="0" x2="0.3" y2="1">
      <stop offset="0" stop-color="#FFFFFF"/>
      <stop offset="0.65" stop-color="#EEF2EC"/>
      <stop offset="1" stop-color="#C3CEC1"/>
    </linearGradient>
    <linearGradient id="band" x1="0" y1="0" x2="1" y2="0">
      <stop offset="0" stop-color="#26457A"/>
      <stop offset="0.5" stop-color="#3A62A8"/>
      <stop offset="1" stop-color="#1F3C6B"/>
    </linearGradient>
    <radialGradient id="broth" cx="0.4" cy="0.3" r="0.85">
      <stop offset="0" stop-color="#FFE394"/>
      <stop offset="0.5" stop-color="#F3B843"/>
      <stop offset="1" stop-color="#C98314"/>
    </radialGradient>
    <linearGradient id="kombu" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="#557547"/>
      <stop offset="1" stop-color="#25391F"/>
    </linearGradient>
    <linearGradient id="flake" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="#FCE1D0"/>
      <stop offset="1" stop-color="#E2A48A"/>
    </linearGradient>
    <linearGradient id="wood" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="#F6DCAE"/>
      <stop offset="1" stop-color="#CC955A"/>
    </linearGradient>
    <filter id="shadow" x="-30%" y="-100%" width="160%" height="300%">
      <feGaussianBlur stdDeviation="4"/>
    </filter>
    <clipPath id="broth-surface">
      <ellipse cx="128" cy="148" rx="82" ry="17"/>
    </clipPath>
  </defs>

  <!-- Tile, kombu green -->
  <rect x="8" y="8" width="240" height="240" rx="56" fill="url(#tile)"/>
  <rect x="8" y="8" width="240" height="240" rx="56" fill="url(#gloss)"/>
  <circle cx="214" cy="52" r="2.2" fill="#C8EBD6" opacity="0.45"/>
  <circle cx="38" cy="92" r="1.6" fill="#C8EBD6" opacity="0.4"/>
  <circle cx="224" cy="186" r="1.8" fill="#C8EBD6" opacity="0.3"/>

  {gauge}

  <!-- Shadow and the back of the rim -->
  <ellipse cx="128" cy="238" rx="66" ry="7" fill="#03170D" opacity="0.5" filter="url(#shadow)"/>
  <ellipse cx="128" cy="146" rx="92" ry="22" fill="#F7F9F5" stroke="#B6C3B4" stroke-width="1.5"/>

  <!-- Broth, with a strip of kombu and bonito flakes -->
  <ellipse cx="128" cy="148" rx="82" ry="17" fill="url(#broth)"/>
  <g clip-path="url(#broth-surface)">
    <ellipse cx="160" cy="142" rx="30" ry="4" fill="#FFFFFF" opacity="0.4"/>
    <path d="M62 155 C74 146 86 158 99 150 C108 145 114 150 120 148 L122 155 C115 157 109 152 100 157 C87 165 75 152 64 160 Z" fill="url(#kombu)"/>
    <path d="M68 154 C77 149 86 155 95 151" fill="none" stroke="#9DBE80" stroke-width="1.3" stroke-linecap="round" opacity="0.75"/>
  </g>
  {flakes}

  {needle}

  <!-- Front of the bowl, with an indigo band -->
  <path d="M36 146 C38 192 76 224 128 224 C180 224 218 192 220 146 A92 22 0 0 1 36 146 Z" fill="url(#bowl)" stroke="#B6C3B4" stroke-width="1.5" stroke-linejoin="round"/>
  <path d="M41 168 C66 181 190 181 215 168 L212 180 C186 193 70 193 44 180 Z" fill="url(#band)"/>
  <path d="M62 173.5 l5 4.5 l5 -4.5 M96 178 l5 4.5 l5 -4.5 M150 178 l5 4.5 l5 -4.5 M184 173.5 l5 4.5 l5 -4.5" fill="none" stroke="#A8C0EC" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/>
  <path d="M50 158 C54 186 80 208 110 214" fill="none" stroke="#FFFFFF" stroke-width="3.2" stroke-linecap="round" opacity="0.9"/>
  <path d="M102 223 L104 232 C108 235 148 235 152 232 L154 223 Z" fill="#D7DFD4" stroke="#B6C3B4" stroke-width="1.2" stroke-linejoin="round"/>
</svg>
"""


def main():
    out = (
        Path(sys.argv[1])
        if len(sys.argv) > 1
        else Path(__file__).with_name("logo.svg")
    )
    flakes = "\n  ".join(
        [flake(158, 152, -10, 1.35), flake(181, 147, 20, 1.1), flake(140, 158, 6, 1.0)]
    )
    out.write_text(
        SVG.replace("{gauge}", gauge())
        .replace("{flakes}", flakes)
        .replace("{needle}", chopstick())
    )
    print(f"Wrote {out}")


if __name__ == "__main__":
    main()
