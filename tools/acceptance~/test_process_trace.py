"""Exercise real Windows process lifetimes without launching Unity."""
import argparse
import json
import importlib.util
import os
from pathlib import Path
import subprocess
import sys
import unittest


class ProcessTraceTests(unittest.TestCase):
    def setUp(self):
        from tooling_test_support import guard_user_wide_state
        guard_user_wide_state(self)

    def launch(self, name, executable, arguments, timeout):
        from riseon.dotnet_process import dotnet_env
        output = self.work/name
        output.mkdir(parents=True, exist_ok=False)
        script = Path(__file__).with_name('trace-process.ps1')
        command = ['powershell.exe', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', str(script),
                   '-Exe', str(executable), '-Arguments', arguments if isinstance(arguments, str) else subprocess.list2cmdline(arguments),
                   '-Project', str(output), '-HiddenDesk', str(self.tooling/'tools/hiddendesk'),
                   '-LogDirectory', str(output), '-Desktop', 'boot-trace-test-'+name, '-TimeoutSeconds', str(timeout)]
        result = subprocess.run(command, capture_output=True, text=True, timeout=timeout+30,
                                creationflags=subprocess.CREATE_NO_WINDOW,
                                env=dotnet_env(DOTNET_CLI_HOME=str(output/'dotnet-home')))
        (output/'receipt.json').write_text(json.dumps({'command': command, 'exit': result.returncode,
            'stdout': result.stdout, 'stderr': result.stderr}, indent=2), encoding='utf-8')
        trace = [json.loads(line)['data'] for line in (output/'processes.jsonl').read_text(encoding='utf-8').splitlines()]
        hidden = [json.loads(line)['data'] for line in (output/'hidden.jsonl').read_text(encoding='utf-8').splitlines()]
        self.assertFalse([entry for entry in trace if entry['kind'] == 'traceError'])
        summary = next(entry for entry in hidden if entry['kind'] == 'summary')
        self.assertEqual(summary['userWindowObservations'], 0)
        self.assertEqual(summary['remainingJobPids'], [])
        return result, trace, hidden

    def test_child_exit_status_is_distinct_from_root_success(self):
        result, trace, hidden = self.launch('child-exit', Path(os.environ['SystemRoot'])/'System32/WindowsPowerShell/v1.0/powershell.exe',
            ['-NoProfile', '-Command', "& $env:ComSpec /c 'exit 7'; exit 0"], 30)
        self.assertEqual(result.returncode, 0, result.stderr)
        starts = [entry for entry in trace if entry['kind'] == 'processStarted']
        child = next(entry for entry in starts if Path(entry.get('image') or '').name.lower() == 'cmd.exe')
        root = next(entry for entry in starts if Path(entry.get('image') or '').name.lower() == 'powershell.exe')
        self.assertEqual(child['parentPid'], root['pid'])
        self.assertTrue(child['inTraceJob'])
        stop = next(entry for entry in trace if entry['kind'] == 'processStopped' and entry['pid'] == child['pid'])
        self.assertEqual(stop['exitStatus'], 7)
        self.assertEqual(stop['createdFileTime'], child['createdFileTime'])
        self.assertGreater(stop['exitedFileTime'], stop['createdFileTime'])

    def test_timeout_records_cleanup_and_native_exit_status(self):
        result, trace, hidden = self.launch('timeout', Path(os.environ['ComSpec']),
            ['/c', 'ping -n 30 127.0.0.1 >NUL'], 2)
        self.assertEqual(result.returncode, 124, result.stderr)
        intent = next(entry for entry in hidden if entry['kind'] == 'timeout')
        summary = next(entry for entry in hidden if entry['kind'] == 'summary')
        self.assertIn(summary['rootPid'], intent['pids'])
        stop = next(entry for entry in trace if entry['kind'] == 'processStopped' and entry['pid'] == summary['rootPid'])
        self.assertEqual(stop['exitStatus'], 124)

    def test_green_editor_does_not_hide_an_early_upm_exit(self):
        spec = importlib.util.spec_from_file_location('trace_unity', Path(__file__).with_name('trace_unity.py'))
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        output = self.work/'health-fixture'
        output.mkdir(parents=True, exist_ok=False)
        def save(name, entries):
            (output/name).write_text(''.join(json.dumps({'data': entry})+'\n' for entry in entries), encoding='utf-8')
        save('hidden.jsonl', [{'kind': 'summary', 'rootPid': 10, 'rootExitCode': 0,
                              'userWindowObservations': 0, 'remainingJobPids': []}])
        trace = [{'kind': 'processStarted', 'pid': 10, 'parentPid': 1, 'image': 'Unity.exe'},
                 {'kind': 'processStopped', 'pid': 10, 'exitKnown': True, 'timesKnown': True, 'exitStatus': 0},
                 {'kind': 'processStarted', 'pid': 20, 'parentPid': 10, 'image': 'UnityPackageManager.exe'},
                 {'kind': 'processStopped', 'pid': 20, 'exitKnown': True, 'timesKnown': True, 'exitStatus': 0xC0000409}]
        save('processes.jsonl', trace)
        (output/'unity.log').write_text('IPC stream failed to read (Not connected)', encoding='utf-8')
        health = module.assess(output)
        self.assertEqual(health['unity_exit'], 0)
        self.assertEqual(health['result'], 'Failed')
        trace[-1]['exitStatus'] = 1
        save('processes.jsonl', trace)
        (output/'unity.log').write_text('[Package Manager] Server process was shutdown', encoding='utf-8')
        self.assertEqual(module.assess(output)['result'], 'Passed')
        trace[1]['exitedFileTime'] = 200
        trace[-1]['exitStatus'] = 100
        trace[-1]['exitedFileTime'] = 201
        save('processes.jsonl', trace)
        (output/'unity.log').write_text('', encoding='utf-8')
        self.assertEqual(module.assess(output)['result'], 'Passed')
        trace[-1]['exitedFileTime'] = 199
        save('processes.jsonl', trace)
        self.assertEqual(module.assess(output)['result'], 'Failed')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--tooling', type=Path, required=True)
    parser.add_argument('--work', type=Path, required=True)
    args = parser.parse_args()
    if sys.platform != 'win32':
        parser.error('These process tests require Windows.')
    ProcessTraceTests.tooling, ProcessTraceTests.work = args.tooling.resolve(), args.work.resolve()
    sys.path[:0] = [str(ProcessTraceTests.tooling/'tools'), str(ProcessTraceTests.tooling/'tests')]
    unittest.main(argv=[sys.argv[0]], verbosity=2)
