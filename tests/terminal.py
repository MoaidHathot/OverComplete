"""Windows ConPTY integration checks. Run after build.ps1 (pywinpty + pyte)."""
import base64
import json
import os
from pathlib import Path
import sys
import tempfile
import threading
import time

import pyte
from winpty import PtyProcess


ROOT = Path(__file__).resolve().parents[1]
DOWN, UP, PAUSE, ESC = '\x1b[B', '\x1b[A', '\x1b[18~', '\x1b'
F1, PAGE_DOWN = '\x1bOP', '\x1b[6~'
# ConPTY's Win32 input protocol identifies VK_SPACE directly. Sending a NUL
# instead depends on how the active keyboard layout produces the @ symbol.
CTRL_SPACE = '\x1b[32;57;0;1;8;1_\x1b[32;57;0;0;0;1_'


class Terminal:
    def __init__(self, home, inbox=False, width=112, height=22, demo=False, cwd=ROOT):
        env = os.environ.copy()
        for name in ('OVERSHELL_TAB_ID', 'OVERSHELL_BLOCK_ID', 'OVERSHELL_ENDPOINT', 'OVERSHELL_TOKEN'):
            env.pop(name, None)
        env['OVERCOMPLETE_HOME'] = home
        env['OC_ROOT'] = str(ROOT)
        if demo:
            env['NUGET_PACKAGES'] = str(Path(home) / 'empty-cache')
        specs = Path(home) / 'specs'
        specs.mkdir(exist_ok=True)
        (specs / 'fixture.json').write_text(json.dumps({'name': 'fixture', 'commands': {
            'orange': {'about': 'Orange command', 'image': 'red.png'}, 'onion': {'about': 'Onion command'}}}))
        (specs / 'red.png').write_bytes(base64.b64decode(
            'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVQIW2P4z8DwHwAFAAH/iZk9HQAAAABJRU5ErkJggg=='))
        code = r'''
            Set-PSReadLineOption -HistorySaveStyle SaveNothing -HistorySavePath "$env:OVERCOMPLETE_HOME/history.txt" -PredictionSource History -PredictionViewStyle ListView
            function global:prompt { 'test> ' }
            function global:fixture($word) { Write-Host "Submitted=[$word]" }
            Import-Module "$env:OC_ROOT/artifacts/OverComplete/OverComplete.psd1" -ErrorAction Stop
            $global:psrlVersion = (Get-Module PSReadLine).Version
            Write-Host "PSReadLine $global:psrlVersion"
            # Use a layout-independent key for CancelLine. ConPTY maps the byte
            # 0x03 to the C position on the *current* Windows keyboard layout.
            Set-PSReadLineKeyHandler -Chord F6 -Function CancelLine
            Set-PSReadLineKeyHandler -Chord F9 -ScriptBlock {
                $status = Get-OverCompleteStatus
                $counts = @([System.Management.Automation.Subsystem.SubsystemManager]::GetSubsystemInfo([System.Management.Automation.Subsystem.SubsystemKind]::CommandPredictor).Implementations | Where-Object Name -eq OverComplete).Count
                [Microsoft.PowerShell.PSConsoleReadLine]::Insert("<on=$($status.Enabled) keys=$($status.Bindings.Count) p=$counts err=$($status.LastError)>")
            }
        '''
        if demo:
            code = code.replace('test> ', 'PS  ~/project > ').replace('Write-Host "PSReadLine $global:psrlVersion"', '')
        self.prompt = 'PS  ~/project >' if demo else 'test>'
        # The host normally imports the first PSReadLine on PSModulePath *before*
        # the startup script. In the second run select the one shipped with pwsh
        # and use its real read loop, without touching the user's module folders.
        if inbox:
            code = 'Import-Module "$PSHOME/Modules/PSReadLine/PSReadLine.psd1"\n' + code + r'''
                while ($true) {
                    [Console]::WriteLine()
                    [Console]::Write((prompt))
                    $null = PSConsoleHostReadLine
                }
            '''
        args = '-NonInteractive ' if inbox else '-NoExit '
        encoded = base64.b64encode(code.encode('utf-16le')).decode('ascii')
        self.screen = pyte.Screen(width, height)
        self.stream = pyte.Stream(self.screen)
        self.received = ''
        self.child = PtyProcess.spawn('pwsh ' + args + '-NoLogo -NoProfile -EncodedCommand ' + encoded,
                                      dimensions=(height, width), env=env, cwd=str(cwd))
        self.reader = threading.Thread(target=self.read, daemon=True)
        self.reader.start()
        self.wait(self.prompt, timeout=12)
        print(next((s.strip() for s in self.screen.display if s.startswith('PSReadLine ')), 'Unknown PSReadLine'))

    def read(self):
        try:
            while self.child.isalive():
                text = self.child.read(16384)
                self.received += text
                self.stream.feed(text)
        except (EOFError, OSError):
            pass

    def wait(self, text, absent=None, timeout=4):
        end = time.monotonic() + timeout
        while time.monotonic() < end:
            screen = '\n'.join(self.screen.display)
            if text in screen and (not absent or absent not in screen):
                return
            time.sleep(.015)
        raise AssertionError(f'Expected {text!r}, absent {absent!r}\n{self.snapshot()}')

    def snapshot(self):
        return '\n'.join(s.rstrip() for s in self.screen.display).strip()

    def key(self, text):
        self.child.write(text)

    def until(self, condition, message):
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline:
            if condition():
                return
            time.sleep(.02)
        raise AssertionError(message + '\n' + self.snapshot())

    def cancel(self):
        self.key('\x1b[17~')
        deadline = time.monotonic() + 4
        while time.monotonic() < deadline:
            if self.snapshot().endswith(self.prompt):
                return
            time.sleep(.015)
        raise AssertionError(f'Prompt did not return:\n{self.snapshot()}')

    def close(self):
        self.child.close(force=True)
        self.reader.join(timeout=1)


def selection_tests(inbox):
    with tempfile.TemporaryDirectory(prefix='oc-projects-') as home:
        root = Path(home)
        parent = Path('src/Features/Operations and Reporting/BackOfficeHost')
        (root / parent).mkdir(parents=True)
        (root / 'src/.git').mkdir()
        (root / 'src/.git/HEAD').write_text('ref: refs/heads/topic/metadata\n')
        (root / 'src/package.json').write_text('{}')
        projects = [parent / f'Northwind.Reporting.Pipeline.Worker{i:02}.csproj' for i in range(14)]
        for i, project in enumerate(projects):
            (root / project).write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                                        f'<TargetFramework>net10.0</TargetFramework><Description>Queue {i:02}</Description>'
                                        '</PropertyGroup></Project>')
        (root / 'specs').mkdir()
        (root / 'specs/wrap.json').write_text(json.dumps({'name': 'wrapdemo', 'commands': {
            'n' * 110: {'about': 'Keep typing across the wrap'}}}))
        term = Terminal(home, inbox, width=114, height=24, cwd=home)
        try:
            term.key('dotnet run --project src')
            term.wait('net10.0')
            term.wait('Worker00.csproj')
            assert '▀' not in term.snapshot(), 'Decorative art replaced project details'
            term.key(DOWN)
            term.wait('Queue 01')
            # Change the source, then navigate after its 1.5 s cache expires.
            # An open list must retain its indices until the user edits the line.
            (root / projects[-1]).unlink()
            time.sleep(1.65)
            term.key(PAGE_DOWN)
            term.wait('10 / 14')
            assert 'Worker00.csproj' in term.snapshot(), 'Viewport moved before the selection reached the edge'
            term.key(DOWN * 3)
            term.wait('13 / 14')
            term.wait('Queue 12')
            term.key(F1)
            term.wait('PROJECT  /  DETAILS')
            term.wait(str(projects[12]))
            term.key(ESC)
            term.wait('13 / 14')
            term.key('\t')
            inserted = f"test> dotnet run --project '{projects[12]}'"
            term.until(lambda: inserted in term.snapshot().replace('\n', '') and 'OverComplete  /' not in term.snapshot(),
                       'Tab did not insert the complete quoted project')
            term.cancel()
            term.key('wrapdemo ' + 'n' * 97)
            term.wait('Keep typing across the wrap')
            term.key('nnnn')
            term.wait('test> wrapdemo ' + 'n' * 99)
            term.key(ESC + 'xy')
            term.until(lambda: term.snapshot().endswith('nnxy') and '─' not in term.snapshot(), 'Stale menu after input wrapped')
            term.cancel()
            term.key('dotnet build --output src')
            term.wait('topic/metadata')
            term.wait('Features/')
            term.wait('package.json')
            print('PASS: full paths, cache expiry, stable viewport, F1, quoted insertion, wrapped input and repository details')
        finally:
            term.close()

        (root / 'appearance.json').write_text(json.dumps({'theme': 'Midnight', 'style': 'Clean'}))
        (root / 'Makefile').write_text('##@ Development\ndev: ## Start the stack\ndev-down: ## Stop the stack\nlint: ## Run linters\n'
                                       '##@ Tests\ntest: ## Unit tests ' + 'x' * 700 + ' end-marker\ntest-e2e: ## Run end-to-end tests\n'
                                       '##@ Release\ndeploy: ## Ship it\nbuild: ## Build the image\n')
        term = Terminal(home, inbox, width=68, height=18, cwd=home)
        try:
            term.key('make ')
            term.wait('1/7')
            for text in ['DEVELOPMENT', 'TESTS', 'RELEASE', 'Start the stack', 'Stop the stack']:
                assert text in term.snapshot(), term.snapshot()
            term.key(DOWN * 3)
            term.wait('4/7')
            term.key(F1)
            term.wait('SCRIPT  /  DETAILS')
            assert 'end-marker' not in term.snapshot(), 'Expected multiple pages of details'
            term.key(PAGE_DOWN)
            term.wait('end-marker')
            term.key(ESC)
            term.wait('4/7')
            term.key('\t')
            term.wait('test> make test ', '4/7')
            print('PASS: Clean groups, scrolling long documentation and selection across headings')
        finally:
            term.close()


def main():
    selection_tests('--inbox' in sys.argv)
    with tempfile.TemporaryDirectory(prefix='overcomplete-') as home:
        term = Terminal(home, inbox='--inbox' in sys.argv)
        try:
            term.key('dnx OverShell -- --up')
            term.wait('OverComplete  /  OverShell')
            term.wait('Replace the UI')
            if '--show' in sys.argv: print(term.snapshot())
            term.key(DOWN)
            term.wait('Upgrade all attached')
            term.key(UP + '\t')
            term.wait('test> dnx OverShell -- --upgrade ', 'OverComplete  /')
            term.cancel()
            term.key('git ch')
            term.wait('cherry-pick')
            term.key(PAUSE + '\x1b[20~')
            term.wait('git ch<on=False keys=1 p=0 err=>', 'OverComplete  /')
            term.cancel()
            term.key('git switch m' + '\x1b[20~')
            term.wait('git switch m<on=False keys=1 p=0 err=>', 'OverComplete  /')
            term.cancel()
            term.key(PAUSE + 'dotnet build --conf')
            term.wait('Set the build configuration')
            term.key(ESC)
            term.wait('dotnet build --conf', 'OverComplete  /')
            term.key('\x1b[20~')
            term.wait('<on=True keys=6 p=1 err=>')
            term.cancel()
            term.key('Get-ChildItem -Fil' + CTRL_SPACE)
            term.wait('OverComplete  /  PowerShell')
            term.key('\t')
            term.wait('test> Get-ChildItem -Filter ', 'OverComplete  /')
            term.cancel()
            term.key('dotnet build --conf\t')
            term.wait('Release')
            term.key('Re\t')
            term.wait('test> dotnet build --configuration Release ', 'OverComplete  /')
            term.cancel()
            term.key('fixture or')
            term.wait('▀▀▀▀')
            term.until(lambda: any(cell.fg == 'ff0000' for line in list(term.screen.buffer.values())
                                   for cell in list(line.values())), 'Expected the selected command’s real thumbnail')
            term.key('\r')  # Unselected Enter must submit the original text.
            if '--inbox' not in sys.argv:
                term.wait('Submitted=[or]', 'OverComplete  /')
                term.key('git --version\r')
                term.wait('git version ')
                term.key('Get-OverCompleteTool | ForEach-Object { "cli:$($_.Name)=$($_.Count)" }\r')
                term.wait('cli:git=1')
            print('PASS: navigation, accept, pause, resume, native values, chained arguments, image preview')
        finally:
            term.close()
        term = Terminal(home, inbox='--inbox' in sys.argv, width=118, height=23)
        try:
            term.key('git ch')
            term.wait('F7  pause')
            term.child.setwinsize(18, 65)
            term.screen.resize(18, 65)
            term.key(DOWN)
            term.wait('2 / 7')
            term.key(ESC + 'eckout')
            term.wait('test> git checkout', 'cherry-pick')
            print('PASS: reflow on simultaneous width and height change; Esc preserves the input')
        finally:
            term.close()
        if '--inbox' not in sys.argv:
            term = Terminal(home, width=124, height=28)
            try:
                config = Path(home) / 'appearance.json'
                term.key('Show-OverCompleteTheme\r')
                term.wait('Afterparty   /   Luxe')
                term.wait('Esc Cancel')
                term.key(DOWN + '\x1b[C')
                term.wait('Miami Vice   /   Neon')
                term.key(ESC)
                term.until(lambda: '\x1b[?1049l' in term.received, 'Studio did not restore the primary screen')
                assert not config.exists(), 'Escape saved preferences'
                term.key('Show-OverCompleteTheme\r')
                term.wait('Afterparty   /   Luxe')
                term.key(DOWN + '\x1b[C' + 'id ')
                term.wait('Miami Vice   /   Neon')
                term.wait('Minimal   ·   Compact')
                term.wait('dnx OverShell -- --up')
                term.key('\r')
                term.until(config.exists, 'Enter did not save preferences')
                assert json.loads(config.read_text()) == dict(theme='Miami Vice', style='Neon', icons='Minimal', density='Compact')
                term.key('git ch')
                term.wait('OVERCOMPLETE  /  git')
                print('PASS: live Theme Studio, palette, style, icons, density, cancel, save and apply')
            finally:
                term.close()
        term = Terminal(home, inbox='--inbox' in sys.argv, width=62, height=12)
        try:
            for i in range(5):
                term.key('buffer' + str(i))
                term.wait('buffer' + str(i))
                term.cancel()
            term.key('git sta')
            term.wait('Show working tree')
            term.key(ESC)
            term.wait('test> git sta', 'Show working tree')
            term.key('tus')
            term.wait('test> git status')
            print('PASS: bottom-of-screen scroll and narrow layout')
        finally:
            term.close()


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    sys.stderr.reconfigure(encoding='utf-8')
    main()
