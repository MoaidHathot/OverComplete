"""Replay the actual preview command's color runs into PNGs for visual QA.

Windows: run build.ps1, install Pillow and pyte, and put ImageMagick on PATH.
The high-resolution illustrations are decoded from the emitted Sixel stream.
"""
import io
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

from PIL import Image, ImageDraw, ImageFont
import pyte


ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'artifacts/previews'
W, H = 12, 26
INK = '#0b0d17'
REGULAR = ImageFont.truetype('C:/Windows/Fonts/CascadiaMono.ttf', 20)
BOLD = ImageFont.truetype('C:/Windows/Fonts/CascadiaMono.ttf', 20)
BOLD.set_variation_by_name('Bold')
SYMBOL = ImageFont.truetype('C:/Windows/Fonts/seguisym.ttf', 19)
DCS = re.compile(r'\x1bP[0-9;]*q.*?\x1b\\', re.DOTALL)


def rgb(value, fallback):
    return '#' + value if re.fullmatch('[a-fA-F0-9]{6}', value) else fallback


def render(vt, cols, rows, padding=18):
    screen = pyte.Screen(cols + 1, rows)
    stream = pyte.Stream(screen)
    start = 0
    rasters = []
    for match in DCS.finditer(vt):
        stream.feed(vt[start:match.start()])
        rasters.append((screen.cursor.x, screen.cursor.y, match.group()))
        start = match.end()
    stream.feed(vt[start:])
    result = Image.new('RGB', (cols * W + padding * 2, rows * H + padding * 2), INK)
    draw = ImageDraw.Draw(result)
    for y in range(rows):
        for x in range(cols):
            cell = screen.buffer[y][x]
            left, top = padding + x * W, padding + y * H
            fg = rgb(cell.fg, '#e7f0ff')
            draw.rectangle((left, top, left + W - 1, top + H - 1), rgb(cell.bg, INK))
            if cell.data == '▀':
                draw.rectangle((left, top, left + W - 1, top + H // 2 - 1), fg)
            elif cell.data != ' ':
                font = SYMBOL if cell.data in '⑂⚑◈▰▣' else BOLD if cell.bold else REGULAR
                draw.text((left + W / 2, top + H / 2 - 1), cell.data, fill=fg, font=font, anchor='mm')
    for x, y, payload in rasters:
        data = subprocess.run(['magick', 'sixel:-', 'png:-'], input=payload.encode('ascii'), capture_output=True, check=True)
        with Image.open(io.BytesIO(data.stdout)) as pic:
            scaled = pic.resize((round(pic.width * W / 10), round(pic.height * H / 20)), Image.Resampling.LANCZOS)
            result.paste(scaled, (padding + x * W, padding + y * H))
    return result


def capture_studio():
    # Run the interactive picker in the same isolated console used for PTY tests.
    sys.path.insert(0, str(ROOT / 'tests'))
    from terminal import Terminal
    with tempfile.TemporaryDirectory() as home:
        term = Terminal(home, width=137, height=30)
        try:
            term.key('Enable-OverComplete -Sixel\r')
            term.until(lambda: term.received.count('test>') >= 2 and term.snapshot().endswith('test>'), 'Session did not initialize')
            term.key('Show-OverCompleteTheme\r')
            term.until(lambda: 'Esc Cancel' in term.received, 'Studio was not painted')
            vt = term.received.split('\x1b[?1049h')[-1]
            if not DCS.search(vt):
                raise RuntimeError('The console must pass Sixel to capture the studio')
            render(vt, 136, 30).save(OUT / 'studio.png')
            term.key('\x1b')
        finally:
            term.close()


def main():
    command = r'''
        $ErrorActionPreference = 'Stop'
        [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
        Import-Module ./artifacts/OverComplete/OverComplete.psd1
        $frames = foreach ($scale in $true,$false) {
            Enable-OverComplete -Sixel:$scale
            foreach ($theme in Get-OverCompleteTheme) {
                $styles = if ($theme.Name -eq 'Afterparty') { 'Luxe','Neon','Compact','Minimal' } else { 'Luxe' }
                foreach ($style in $styles) {
                    $lines = Show-OverCompleteTheme $theme.Name -Style $style -Preview
                    [pscustomobject]@{ name=$theme.Name; style=$style; sixel=$scale; lines=$lines; accent=$theme.Accent }
                }
            }
        }
        [Console]::Write(($frames | ConvertTo-Json -Depth 5 -Compress))
    '''
    OUT.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as home:
        data = subprocess.check_output(['pwsh', '-NoProfile', '-NonInteractive', '-Command', command],
                                       cwd=ROOT, env={**os.environ, 'OVERCOMPLETE_HOME': home})
    frames = json.loads(data)
    sheet = Image.new('RGB', (3 * 932 + 24, 8 * 368 + 24), INK)
    draw = ImageDraw.Draw(sheet)
    i = 0
    for frame in frames:
        name, style = frame['name'], frame['style']
        slug = name.lower().replace(' ', '-')
        if style != 'Luxe':
            slug += '-' + style.lower()
        width = {'Compact': 78, 'Minimal': 86}.get(style, 104)
        image = render('\r\n'.join(frame['lines']), width, len(frame['lines']))
        if not frame['sixel']:
            slug += '-cells'
        elif style == 'Luxe':
            left, top = 24 + i % 3 * 932, 24 + i // 3 * 368
            draw.text((left + 12, top), name, fill='#edf1ff', font=BOLD)
            draw.rectangle((left + 872, top + 10, left + 904, top + 15), frame['accent'])
            sheet.paste(image.resize((916, 304), Image.Resampling.LANCZOS), (left, top + 34))
            i += 1
        image.save(OUT / (slug + '.png'))
    sheet.save(OUT / 'collection.png')
    print(f'{len(frames)} actual frames and {i} theme cards in {OUT}')
    if '--studio' in sys.argv:
        capture_studio()


if __name__ == '__main__':
    main()
