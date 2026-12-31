"""Prepare the offline gallery and record two sample sessions in private ConPTYs."""
import json
import shutil
from pathlib import Path
import subprocess
import sys
import tempfile
import time
from PIL import Image
from render_gallery import render, OUT, ROOT

sys.path.insert(0, str(ROOT / 'tests'))
from terminal import Terminal, DOWN, UP, ESC

SITE = ROOT / 'site'
MEDIA = SITE / 'media'
MEDIA.mkdir(exist_ok=True)


def gallery():
    for name in ['native.png', 'clean.png']:
        shutil.copyfile(ROOT / 'docs' / name, MEDIA / name)
    themes = []
    for t in json.loads((ROOT / 'src/OverComplete/Menu/themes.json').read_text(encoding='utf-8')):
        slug = t['name'].lower().replace(' ', '-')
        stops = [t['colors'][s] for s in ['accent', 'secondary', 'highlight']]
        for suffix in ['', '-cells']:
            with Image.open(OUT / f'{slug}{suffix}.png') as image:
                image.save(MEDIA / f'{slug}{suffix}.webp', quality=94, method=6)
        themes.append(dict(name=t['name'], slug=slug, art=t['art'], stops=stops,
                           color=stops[0] if t['group'] not in ('Daylight', 'Original') else '#f3eeff'))
    (SITE / 'themes.js').write_text('const palettes = ' + json.dumps(themes, indent=2) + ';\n', encoding='utf-8', newline='\n')


def record(name):
    with tempfile.TemporaryDirectory() as home:
        cols, rows = (120, 24) if name == 'studio' else (108, 21)
        term = Terminal(home, width=cols, height=rows, demo=True)
        encoder = None
        previous = None

        def shot(frame_count, keys='', expected=None):
            nonlocal encoder, previous
            if keys:
                term.key(keys)
            if expected:
                term.wait(expected)
            time.sleep(.15)
            vt = term.received
            if name == 'studio' and '\x1b[?1049h' in vt:
                vt = vt.split('\x1b[?1049h')[-1]
            frame = render(vt, cols - 1, rows)
            if encoder is None:
                encoder = subprocess.Popen(['ffmpeg', '-v', 'error', '-y', '-f', 'rawvideo', '-pix_fmt', 'rgb24',
                    '-s', f'{frame.width}x{frame.height}', '-r', '15', '-i', '-', '-an', '-codec:v', 'libx264',
                    '-crf', '16', '-pix_fmt', 'yuv420p', '-movflags', '+faststart', str(MEDIA / (name + '.mp4'))], stdin=subprocess.PIPE)
            if previous is not None:
                encoder.stdin.write(Image.blend(previous, frame, .65).tobytes())
            encoder.stdin.write(frame.tobytes() * frame_count)
            previous = frame

        try:
            shot(6)
            if name == 'typing':
                shot(6, 'git')
                shot(17, ' ', 'OverComplete  /  git')
                shot(5, 'c')
                shot(21, 'h', 'cherry-pick')
                shot(10, DOWN)
                shot(12, UP)
                shot(12, '\t', 'git checkout ')
                term.key(ESC)
                time.sleep(.2)
                term.cancel()
                shot(5, 'dnx')
                shot(13, ' OverShell ', 'no-http-cache')
                shot(16, '-- ', 'OverComplete  /  OverShell')
                shot(23, '--up', 'Replace the UI')
                shot(18, '\t', 'dnx OverShell -- --upgrade')
            else:
                shot(10, 'Show-OverCompleteTheme')
                shot(22, '\r', 'Theme Studio')
                for key in (DOWN, '\x1b[C', DOWN, DOWN, DOWN, DOWN, ' ', ' '):
                    shot(14, key)
        finally:
            term.close()
            if encoder:
                encoder.stdin.close()
                if encoder.wait() != 0:
                    raise RuntimeError('Video encoding failed')


if __name__ == '__main__':
    gallery()
    if '--record' in sys.argv:
        record('typing')
        record('studio')
