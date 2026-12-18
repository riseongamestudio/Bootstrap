"""Exercise pack entry points against one shared Unity launcher contract.

Run from a checkout with the sibling pack repos; no Unity installation is used.
"""
import argparse
import contextlib
import importlib.util
import io
import json
from pathlib import Path
import subprocess
import sys
import tarfile
import tempfile
import types
import unittest
from unittest.mock import patch


def load(path):
    spec = importlib.util.spec_from_file_location('pack_entry', path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


class LaunchContractTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory(prefix='pack launch contract ')
        self.addCleanup(folder.cleanup)
        self.work = Path(folder.name)
        self.calls = []
        self.code = 0
        self.helper = types.ModuleType('riseon.unity_process')
        self.helper.run_unity = self.launch
        self.enterContext(patch.dict(sys.modules, {'riseon.unity_process': self.helper}))
        self.enterContext(patch.object(sys, 'path', list(sys.path)))

    def launch(self, unity, arguments, log, timeout, **options):
        self.calls.append((unity, list(arguments), Path(log), timeout, options))
        self.assertNotIn('-logFile', arguments)
        self.assertNotIn('-upmLogFile', arguments)
        if '-createProject' in arguments:
            project = Path(arguments[arguments.index('-createProject')+1])
            (project/'ProjectSettings').mkdir(parents=True)
            (project/'ProjectSettings/ProjectSettings.asset').write_text('  scriptingDefineSymbols: {}\n')
            (project/'Assets').mkdir()
            return 0
        Path(log).parent.mkdir(parents=True, exist_ok=True)
        Path(log).write_text('fixture log\n')
        return self.code

    def invoke(self, module, arguments):
        with patch.object(sys, 'argv', [module.__file__, *map(str, arguments)]), contextlib.redirect_stdout(io.StringIO()):
            module.main()

    def project(self, name):
        project = self.work/name
        (project/'Packages').mkdir(parents=True)
        package = project/'LocalPackages/com.riseon.bootstrap'
        package.mkdir(parents=True)
        (project/'Packages/manifest.json').write_text(json.dumps({'dependencies': {
            'com.riseon.bootstrap': 'file:'+package.as_posix()}}))
        return project

    def test_bootstrapper_all_cases_delegate_and_preserve_failure(self):
        module = load(Path(__file__).with_name('run.py'))
        for case in ['targets', 'addressables', 'template', 'sandbox', 'settings']:
            for code in [0, 124, 126]:
                with self.subTest(case=case, code=code):
                    self.calls.clear()
                    self.code = code
                    project = self.project(case+str(code))
                    args = ['--project', project, '--unity', 'Unity.exe', '--tooling', self.work, '--case', case]
                    if code:
                        with self.assertRaises(SystemExit) as error:
                            self.invoke(module, args)
                        self.assertEqual(error.exception.code, code)
                    else:
                        self.invoke(module, args)
                    self.assertEqual(len(self.calls), 2 if code == 0 and case in ['targets', 'template'] else 1)
                    self.assertIn('-force-d3d11' if case == 'settings' else '-nographics', self.calls[0][1])
                    self.assertEqual(self.calls[0][-1]['cwd'], project)

    def test_module_matrices_delegate_create_headless_and_graphics(self):
        for repo, script in [('Audio', 'test-scene-module.py'), ('Achievement', 'test-debug-module.py'),
                             ('Data', 'test-debug-module.py')]:
            module = load(self.repos/repo/'tools'/script)
            # Package copying is outside the launch contract; keep only its manifest.
            def copy(source, destination):
                destination.mkdir(parents=True, exist_ok=True)
                (destination/'package.json').write_bytes((source/'package.json').read_bytes())
            for graphics in [False, True]:
                for code in [0, 124, 126]:
                    with self.subTest(repo=repo, graphics=graphics, code=code):
                        self.calls.clear()
                        self.code = code
                        project = self.work/(repo+str(graphics)+str(code))
                        odin = self.work/'odin'
                        odin.mkdir(exist_ok=True)
                        args = ['--unity', 'Unity.exe', '--odin-source', odin, '--hiddendesk', self.work/'tools/hiddendesk/hiddendesk.ps1',
                                '--output', project, '--phase', 'import', '--scene' if repo == 'Audio' else '--package',
                                'without' if repo == 'Audio' else 'Core']
                        if graphics:
                            args.append('--graphics')
                        with patch.object(module, 'copy_source', copy), patch.object(subprocess, 'Popen', side_effect=AssertionError('Direct process launch')):
                            if code:
                                with self.assertRaises(RuntimeError):
                                    self.invoke(module, args)
                            else:
                                self.invoke(module, args)
                        self.assertEqual(len(self.calls), 2)
                        self.assertIn('-createProject', self.calls[0][1])
                        self.assertIn('-force-d3d11' if graphics else '-nographics', self.calls[1][1])
                        receipt = json.loads((project.parent/(project.name+'-reports/import.receipt.json')).read_text())
                        self.assertEqual(receipt['exit'], code)

    def test_cloud_all_execution_stages_preserve_exit_and_arguments(self):
        module = load(self.repos/'Data/tools/cloud_acceptance.py')
        for stage in ['setup', 'fixture', 'edit', 'play', 'compile', 'capture']:
            for code in [0, 124, 126]:
                with self.subTest(stage=stage, code=code):
                    self.calls.clear()
                    self.code = code
                    project = self.work/'cloud project'
                    with self.assertRaises(SystemExit) as error:
                        self.invoke(module, ['--project', project, '--unity', 'Unity.exe', '--tooling', self.work, '--stage', stage])
                    self.assertEqual(error.exception.code, code)
                    self.assertEqual(len(self.calls), 1)
                    self.assertIn('-force-d3d11' if stage == 'capture' else '-nographics', self.calls[0][1])
                    self.assertEqual(self.calls[0][-1]['cwd'], project)

    @unittest.skipUnless(sys.platform == 'win32', 'PowerShell caller')
    def test_localization_spaces_graphics_prepare_recursion_and_exit(self):
        from tooling_test_support import guard_user_wide_state
        guard_user_wide_state(self)
        tooling = self.work/'tooling with spaces'
        (tooling/'tools').mkdir(parents=True)
        (tooling/'tools/unity.py').write_text(
            'import json, pathlib, sys\n'
            f'p=pathlib.Path({str(self.work/"calls.jsonl")!r})\n'
            'with p.open("a") as f: f.write(json.dumps(sys.argv[1:])+"\\n")\n'
            'sys.exit(126 if "-runTests" in sys.argv else 0)\n')
        project = self.work/'localization project'
        package = project/'LocalPackages/com.riseon.localization'
        package.mkdir(parents=True)
        (package/'package.json').write_text('{}')
        output = self.work/'output with spaces'
        base = ['powershell.exe', '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File',
                str(self.repos/'Localization/tools/verify-unity.ps1'), '-Project', str(project),
                '-Tooling', str(tooling), '-Output', str(output), '-Graphics']
        for operation, expected in [('Compile', 0), ('EditMode', 126)]:
            result = subprocess.run([*base, '-Operation', operation], capture_output=True, text=True, timeout=30,
                                    creationflags=subprocess.CREATE_NO_WINDOW)
            self.assertEqual(result.returncode, expected, result.stdout+result.stderr)
        archive = project/'Library/PackageCache/com.unity.ugui@fixture/Package Resources/TMP Essential Resources.unitypackage'
        archive.parent.mkdir(parents=True)
        with tarfile.open(archive, 'w:gz'):
            pass
        result = subprocess.run([*base, '-Operation', 'Prepare'], capture_output=True, text=True, timeout=30,
                                creationflags=subprocess.CREATE_NO_WINDOW)
        self.assertEqual(result.returncode, 0, result.stdout+result.stderr)
        rows = [json.loads(line) for line in (self.work/'calls.jsonl').read_text().splitlines()]
        self.assertEqual(len(rows), 5)
        self.assertIn('RiseOn.Localization.Tests.LocalizationAcceptance.Prepare', rows[3])
        self.assertIn('RiseOn.Localization.Tests.LocalizationAcceptance.CompletePrepare', rows[4])
        for arguments in rows:
            self.assertIn(str(project), arguments)
            self.assertIn(str(output/'prerequisites') if arguments is rows[2] else str(output), arguments)
            self.assertIn('-force-d3d11', arguments)
            self.assertNotIn('-nographics', arguments)
        self.assertEqual((output/'editmode.exit').read_text(encoding='utf-8-sig').strip(), '126')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--repos-root', type=Path, default=Path(__file__).resolve().parents[3])
    parser.add_argument('--tooling', type=Path, required=True)
    args = parser.parse_args()
    LaunchContractTests.repos = args.repos_root.resolve()
    sys.path[:0] = [str(args.tooling.resolve()/'tests'), str(args.tooling.resolve()/'tools')]
    unittest.main(argv=[sys.argv[0]], verbosity=2)
