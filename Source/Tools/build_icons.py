r"""Builds Source/Icons.cs: the icons of the window.

Three sources, all kept outside the project and not shipped:
  Lucide (ISC)        E:\TOOLS\Lucide-Icons\package        icons by meaning, 24x24 strokes
  Simple Icons (CC0)  E:\TOOLS\Simple-Icons                brand marks with their colours, 24x24 fills
  Devicons (MIT)      E:\TOOLS\Devicons\SVG\Color          the logos of Python and VS Code, colour paths on 600x600

Only the icons named below are carried into the program. Lucide draws with paths, circles, rectangles, lines and
polylines; each icon is turned into one path (Avalonia draws it as a stroke of width 2 on a 24 grid).
Run: py -3.12 Source/Tools/build_icons.py
"""
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
LUCIDE = Path(r'E:\TOOLS\Lucide-Icons\package')
SIMPLE = Path(r'E:\TOOLS\Simple-Icons')
OUT = ROOT / 'Source' / 'Icons.cs'

# Lucide icons by name: the sections, the modes, the buttons, the rows of the cards.
LUCIDE_NAMES = [
    # the sections on top (PowerShell and Windows Terminal have no mark of their own that may be used: the prompt says it)
    'terminal', 'square-terminal',
    # the tools at the bottom and the modes of a section
    'folder-archive', 'info', 'monitor', 'usb',
    # the permanent buttons and the actions
    'download', 'package-check', 'play', 'refresh-cw', 'search', 'check', 'x', 'trash', 'rotate-ccw', 'undo-2',
    'folder-open', 'external-link', 'book-open', 'scroll-text', 'copy', 'triangle-alert', 'puzzle', 'sliders-horizontal',
    'file-text', 'square-pen', 'settings', 'shield-check', 'list-checks', 'circle-check',
    # the look
    'moon', 'sun',
    # GIT, AI CLI: the agents, signing in and out, the font, the keys, taking from the machine; Antigravity CLI has no mark that may be used
    'bot', 'log-in', 'log-out', 'type', 'keyboard', 'import', 'user-round-check', 'orbit',
    'wrench', 'bot-message-square', 'chevron-up', 'chevron-down',
]

# Simple Icons slugs: the links.
BRANDS = ['github']

# Devicons (MIT, E:\TOOLS\Devicons\SVG\Color): the marks of Python and VS Code, which Simple Icons no longer carry (VS Code) or carry in one
# colour (Python), and the marks of Git, Claude, OpenAI (Codex) and Grok. A mark is a list of filled paths on a 600x600 grid; a gradient is taken as its first colour. VS Code is drawn as the outline
# its mask cuts, in the blue of its mark.
DEVICONS = Path(r'E:\TOOLS\Devicons\SVG\Color')
LOGOS = {'python': 'python.svg', 'vscode': 'visual-studio-code.svg', 'git': 'git-icon.svg',
         'claude': 'claude-icon.svg', 'openai': 'openai-icon.svg', 'grok': 'grok-icon.svg'}

nodes = json.loads((LUCIDE / 'icon-nodes.json').read_text(encoding='utf-8'))


def num(v):
    return float(v)


def fmt(x):
    s = f'{x:.3f}'.rstrip('0').rstrip('.')
    return s if s not in ('-0', '') else '0'



def absolute_start(d):
    """A path element that starts with a lower-case m starts at an absolute point; once several elements are joined
    into one path that m would be relative to the end of the previous one. Rewritten as M, and the pairs that follow
    the first (implicit relative line-to) get their l."""
    m = re.match(r'^\s*m\s*(-?[\d.]+)[\s,]*(-?[\d.]+)(.*)$', d, re.S)
    if not m:
        return d
    x, y, rest = m.group(1), m.group(2), m.group(3)
    rest = rest.lstrip()
    if rest and (rest[0] in '-.' or rest[0].isdigit()):
        rest = 'l' + rest
    return f'M{x} {y}' + rest


def to_path(icon):
    parts = []
    for tag, a in nodes[icon]:
        if tag == 'path':
            parts.append(absolute_start(a['d']))
        elif tag == 'circle':
            cx, cy, r = num(a['cx']), num(a['cy']), num(a['r'])
            parts.append(f'M{fmt(cx - r)} {fmt(cy)}a{fmt(r)} {fmt(r)} 0 1 0 {fmt(2 * r)} 0a{fmt(r)} {fmt(r)} 0 1 0 {fmt(-2 * r)} 0')
        elif tag == 'ellipse':
            cx, cy, rx, ry = num(a['cx']), num(a['cy']), num(a['rx']), num(a['ry'])
            parts.append(f'M{fmt(cx - rx)} {fmt(cy)}a{fmt(rx)} {fmt(ry)} 0 1 0 {fmt(2 * rx)} 0a{fmt(rx)} {fmt(ry)} 0 1 0 {fmt(-2 * rx)} 0')
        elif tag == 'line':
            parts.append(f"M{fmt(num(a['x1']))} {fmt(num(a['y1']))}L{fmt(num(a['x2']))} {fmt(num(a['y2']))}")
        elif tag in ('polyline', 'polygon'):
            pts = [p for p in re.split(r'[\s,]+', a['points'].strip()) if p]
            pairs = [f'{pts[i]} {pts[i + 1]}' for i in range(0, len(pts), 2)]
            parts.append('M' + ' L'.join(pairs) + ('z' if tag == 'polygon' else ''))
        elif tag == 'rect':
            x, y, w, h = num(a['x']), num(a['y']), num(a['width']), num(a['height'])
            rx = num(a.get('rx', a.get('ry', 0)))
            ry = num(a.get('ry', a.get('rx', 0)))
            if rx == 0:
                parts.append(f'M{fmt(x)} {fmt(y)}h{fmt(w)}v{fmt(h)}h{fmt(-w)}z')
            else:
                parts.append(
                    f'M{fmt(x + rx)} {fmt(y)}h{fmt(w - 2 * rx)}a{fmt(rx)} {fmt(ry)} 0 0 1 {fmt(rx)} {fmt(ry)}'
                    f'v{fmt(h - 2 * ry)}a{fmt(rx)} {fmt(ry)} 0 0 1 {fmt(-rx)} {fmt(ry)}'
                    f'h{fmt(-(w - 2 * rx))}a{fmt(rx)} {fmt(ry)} 0 0 1 {fmt(-rx)} {fmt(-ry)}'
                    f'v{fmt(-(h - 2 * ry))}a{fmt(rx)} {fmt(ry)} 0 0 1 {fmt(rx)} {fmt(-ry)}z')
        else:
            raise SystemExit(f'{icon}: unknown element {tag}')
    return ' '.join(parts)


def cs(s):
    return s.replace('\\', '\\\\').replace('"', '\\"')


for icon in LUCIDE_NAMES:
    if icon not in nodes:
        raise SystemExit(f'Lucide has no icon "{icon}"')

data = json.loads((SIMPLE / 'simple-icons.json').read_text(encoding='utf-8'))
icons = data if isinstance(data, list) else data.get('icons', [])
hexes = {i['slug']: i['hex'] for i in icons if i.get('slug')}

lucide = '\n'.join(f'        ["{n}"] = "{cs(to_path(n))}",' for n in LUCIDE_NAMES)
brands = []
for slug in BRANDS:
    svg = (SIMPLE / 'SVG' / f'{slug}.svg').read_text(encoding='utf-8')
    path = re.search(r'<path d="([^"]+)"', svg).group(1)
    brands.append(f'        ["{slug}"] = ("#{hexes[slug]}", "{cs(path)}"),')


def logo(name, file):
    svg = (DEVICONS / file).read_text(encoding='utf-8')
    stops = dict(re.findall(r'<linearGradient id="([^"]+)"[^>]*>\s*<stop stop-color="(#[0-9A-Fa-f]{6})"', svg))
    if name == 'vscode':
        mask = re.search(r'<mask[^>]*>\s*<path fill="#fff" d="([^"]+)"', svg).group(1)
        return [('#23AAF2', mask)]
    # what is drawn: the paths outside <defs> (clip paths and gradients live there); a path with no fill of its own takes the fill of the
    # picture, and "currentColor" or black means "the colour of the text" (the window draws such a logo in its foreground)
    body = re.sub(r'<defs>.*?</defs>', '', svg, flags=re.S)
    root = re.search(r'<svg[^>]*>', svg).group(0)
    inherited = '#000000' if re.search(r'fill="currentColor"', root) else None
    parts = []
    for tag in re.findall(r'<path\b[^>]*>', body):
        d = re.search(r'\sd="([^"]+)"', tag).group(1)
        fill = re.search(r'\sfill="([^"]+)"', tag)
        fill = fill.group(1) if fill else inherited
        if fill is None or fill == 'none':
            continue
        m = re.match(r'url\(#([^)]+)\)', fill)
        fill = stops[m.group(1)] if m else fill
        if fill.lower() in ('#000', 'currentcolor'):
            fill = '#000000'
        parts.append((fill, d))
    return parts


logos = []
for name, file in LOGOS.items():
    items = ', '.join(f'("{h}", "{cs(d)}")' for h, d in logo(name, file))
    logos.append(f'        ["{name}"] = new[] {{ {items} }},')

OUT.write_text(f'''// Generated by Source/Tools/build_icons.py from Lucide (ISC), Simple Icons (CC0) and Devicons (MIT) - do not edit by hand.
using System.Collections.Generic;

namespace AudionSystemManager;

/// <summary>The icons of the window: Lucide by name (24x24 strokes), brand marks (colour, 24x24 fill), logos (colour paths, 600x600).</summary>
public static class Icons
{{
    public static readonly IReadOnlyDictionary<string, string> Lucide = new Dictionary<string, string>
    {{
{lucide}
    }};

    public static readonly IReadOnlyDictionary<string, (string Hex, string Path)> Brands = new Dictionary<string, (string, string)>
    {{
{chr(10).join(brands)}
    }};

    public static readonly IReadOnlyDictionary<string, (string Hex, string Path)[]> Logos = new Dictionary<string, (string, string)[]>
    {{
{chr(10).join(logos)}
    }};
}}
''', encoding='utf-8')
print(f'{len(LUCIDE_NAMES)} Lucide icons, {len(BRANDS)} brands, {len(LOGOS)} logos -> {OUT}')
