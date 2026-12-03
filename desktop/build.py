"""Build the standalone Windows pets from their two approved Codex sprite sheets."""
import argparse
import os
from pathlib import Path
import subprocess
import tempfile

from PIL import Image


def main():
    here = Path(__file__).resolve().parent
    repo = here.parent
    pets = Path(os.environ.get('CODEX_HOME') or Path.home() / '.codex') / 'pets'
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--solo-atlas', type=Path, default=repo / 'spritesheet.webp')
    parser.add_argument('--duo-atlas', type=Path, default=pets / 'jiayin-xiaodou' / 'spritesheet.webp')
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    framework = Path(os.environ['WINDIR']) / 'Microsoft.NET' / 'Framework64' / 'v4.0.30319'
    output = args.output.resolve()
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output.parent) as scratch:
        stage = Path(scratch)
        exe = stage / 'AstraYaoPets.exe'
        cmd = [str(framework / 'csc.exe'), '/nologo', '/target:winexe', '/platform:anycpu',
               '/optimize+', '/codepage:65001', '/out:' + str(exe)]
        for dll in ['WPF/WindowsBase', 'WPF/PresentationCore', 'WPF/PresentationFramework', 'System.Xaml']:
            cmd.append('/reference:' + str(framework / (dll + '.dll')))
        for pet, path in [('jiayin', args.solo_atlas), ('jiayin-xiaodou', args.duo_atlas)]:
            with Image.open(path) as original:
                if original.size != (1536, 2288):
                    raise ValueError(f'Expected a v2 sprite sheet at {path}')
                sprite = original.convert('RGBA')
            png = stage / (pet + '.png')
            sprite.save(png)
            with Image.open(png) as packed:
                if packed.tobytes() != sprite.tobytes():
                    raise ValueError(f'PNG conversion changed pixels in {path}')
            cmd.append(f'/resource:{png},{png.name}')
        icon = stage / 'AstraYao.ico'
        with Image.open(repo / 'assets' / 'icon-180.png') as original:
            original.save(icon, sizes=[(16,16), (32,32), (48,48), (128,128)])
        cmd.extend(['/win32icon:' + str(icon), str(here / 'AstraYaoPets.cs')])
        subprocess.run(cmd, check=True)
        os.replace(exe, output)
    print(output)


if __name__ == '__main__':
    main()
