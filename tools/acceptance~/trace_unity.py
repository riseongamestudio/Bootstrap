"""Run one Windows Unity batch with hidden-desktop and child-process evidence."""
import argparse
import datetime
import hashlib
import json
from pathlib import Path
import subprocess
import shutil
import sys
import time
import unittest
import xml.etree.ElementTree as ET


def assess(output):
    """Do not treat a surviving Editor as proof that its package server survived."""
    output = Path(output)
    errors = []
    unity_exit = None
    upm = []
    try:
        hidden = [json.loads(line)['data'] for line in (output/'hidden.jsonl').read_text(encoding='utf-8').splitlines()]
        trace = [json.loads(line)['data'] for line in (output/'processes.jsonl').read_text(encoding='utf-8').splitlines()]
        summary = next(entry for entry in hidden if entry['kind'] == 'summary')
        unity_exit = summary['rootExitCode']
        if unity_exit != 0:
            errors.append('The root Unity process did not exit successfully.')
        if summary['userWindowObservations'] or summary['remainingJobPids']:
            errors.append('The hidden desktop run leaked windows or retained job processes.')
        errors += [entry['error'] for entry in trace if entry['kind'] == 'traceError']
        starts = {entry['pid']: entry for entry in trace if entry['kind'] == 'processStarted'}
        stops = {entry['pid']: entry for entry in trace if entry['kind'] == 'processStopped'}
        root_start, root_stop = starts.get(summary['rootPid']), stops.get(summary['rootPid'])
        if not root_start or not root_stop or not root_stop['exitKnown'] or not root_stop['timesKnown']:
            errors.append('The root Unity process has no complete native lifetime evidence.')
        log = (output/'unity.log').read_text(encoding='utf-8', errors='replace')
        lost_ipc = any('IPC stream failed to read (Not connected)' in line or
                       ('IPCStream (Upm-' in line and 'failed to read (Not connected)' in line)
                       for line in log.splitlines())
        shutdown = '[Package Manager] Server process was shutdown' in log
        for pid, entry in starts.items():
            if entry['parentPid'] != summary['rootPid'] or Path(entry.get('image') or '').name.lower() != 'unitypackagemanager.exe':
                continue
            stop = stops.get(pid)
            upm.append({'pid': pid, 'exit_status': stop['exitStatus'] if stop else None})
            if not stop or not stop['exitKnown'] or not stop['timesKnown']:
                errors.append('UPM '+str(pid)+' has no complete native exit evidence.')
            else:
                parent_exit = (root_stop or {}).get('exitedFileTime')
                child_exit = stop.get('exitedFileTime')
                parent_gone = (stop['exitStatus'] == 100 and parent_exit is not None
                               and child_exit is not None and child_exit > parent_exit)
                normal_shutdown = (stop['exitStatus'] in (0, 1) and shutdown) or parent_gone
                if lost_ipc or not normal_shutdown:
                    errors.append('UPM '+str(pid)+' did not follow the observed normal Unity shutdown pattern.')
        if not upm:
            errors.append('No root Unity package server lifetime was captured.')
        if lost_ipc:
            errors.append('Unity lost its UPM IPC connection.')
    except Exception as error:
        errors.append('Incomplete process evidence: '+repr(error))
    return {'result': 'Failed' if errors else 'Passed', 'unity_exit': unity_exit, 'upm': upm, 'errors': errors}


def run(unity, project, tooling, output, arguments, timeout=1200):
    if sys.platform != 'win32':
        raise ValueError('This process tracer requires Windows.')
    if timeout <= 0:
        raise ValueError('Timeout must be positive.')
    unity, project, tooling, output = [Path(p).resolve() for p in (unity, project, tooling, output)]
    if not unity.is_file() or not (project/'Packages/manifest.json').is_file():
        raise ValueError('Use a Unity executable and an isolated Unity project.')
    package = Path(__file__).resolve().parents[2]
    if project == package or package in project.parents:
        raise ValueError('Use a project outside the package repository.')
    forbidden = {'-projectpath', '-logfile', '-upmlogfile', '-batchmode', '-nographics'}
    if any(value.lower() in forbidden for value in arguments):
        raise ValueError('The runner owns project, log and rendering arguments.')
    report = None
    flags = [value.lower() for value in arguments]
    if '-runtests' in flags:
        index = flags.index('-testresults') if '-testresults' in flags else len(arguments)
        if index+1 >= len(arguments):
            raise ValueError('Supply a new -testResults XML file when running tests.')
        report = Path(arguments[index+1])
        report = report.resolve() if report.is_absolute() else (project/report).resolve()
        if report.exists():
            raise ValueError('The test report already exists; use a new path.')
    output.mkdir(parents=True, exist_ok=False)
    sys.path[:0] = [str(tooling/'tools'), str(tooling/'tests')]
    from riseon.dotnet_process import dotnet_env
    from tooling_test_support import guard_user_wide_state, user_wide_state
    script = Path(__file__).with_name('trace-process.ps1')
    hidden = tooling/'tools/hiddendesk'
    unity_args = ['-batchmode', '-force-d3d11', '-debugCodeOptimization', '-job-worker-count', '2',
                  '-projectPath', str(project), '-logFile', str(output/'unity.log'),
                  '-upmLogFile', str(output/'upm.log'), *arguments]
    command = ['powershell.exe', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', str(script),
               '-Exe', str(unity), '-Arguments', subprocess.list2cmdline(unity_args),
               '-Project', str(project), '-HiddenDesk', str(hidden), '-LogDirectory', str(output),
               '-Desktop', 'boot-acceptance-'+hashlib.sha256(str(output).encode()).hexdigest()[:16],
               '-TimeoutSeconds', str(timeout)]
    receipt = {'started_utc': datetime.datetime.now(datetime.timezone.utc).isoformat(),
               'command': command, 'unity_arguments': unity_args, 'source_sha256': {}}
    for path in [Path(__file__), script, script.with_name('ProcessTrace.cs'), hidden/'hiddendesk.cs', hidden/'UnityLifetime.cs']:
        receipt['source_sha256'][str(path)] = hashlib.sha256(path.read_bytes()).hexdigest()
    case = unittest.TestCase()
    before = user_wide_state(unity=True)
    guard_user_wide_state(case, unity=True)
    started = time.monotonic()
    try:
        process = subprocess.run(command, capture_output=True, text=True, timeout=timeout+60,
                                 creationflags=subprocess.CREATE_NO_WINDOW,
                                 env=dotnet_env(DOTNET_CLI_HOME=str(output/'dotnet-home')))
        receipt.update(exit=process.returncode, launch_exit=process.returncode, stdout=process.stdout, stderr=process.stderr)
    except Exception as error:
        receipt.update(error=repr(error))
        raise
    finally:
        errors = []
        while case._cleanups:
            callback, args, kwargs = case._cleanups.pop()
            try:
                callback(*args, **kwargs)
            except Exception as error:
                errors.append(str(error))
        after = user_wide_state(unity=True)
        def leaves(value, prefix=''):
            if isinstance(value, dict):
                result = {}
                for key, child in value.items():
                    result.update(leaves(child, prefix+'/'+key))
                return result
            return {prefix: hashlib.sha256(repr(value).encode()).hexdigest()}
        old, new = leaves(before), leaves(after)
        receipt['guard'] = {'errors': errors, 'changed_leaf_names': sorted(
            key for key in old.keys() | new.keys() if old.get(key) != new.get(key))}
        receipt['seconds'] = round(time.monotonic()-started, 3)
        try:
            entries = [json.loads(line)['data'] for line in (output/'hidden.jsonl').read_text(encoding='utf-8').splitlines()]
            logs = next((entry for entry in entries if entry['kind'] == 'unityLogs'), None)
            if logs:
                receipt['canonical_logs'] = logs
                upm_log = Path(logs['upmLog'])
                if upm_log.is_file():
                    shutil.copyfile(upm_log, output/'upm.log')
        except Exception as error:
            receipt['log_evidence_error'] = repr(error)
            if receipt.get('exit') == 0:
                receipt['exit'] = 126
        receipt['process_health'] = assess(output)
        receipt['unity_exit'] = receipt['process_health']['unity_exit']
        report_error = None
        if report is not None:
            try:
                attributes = ET.parse(report).getroot().attrib
                receipt['test_report'] = {'path': str(report), **attributes}
                if attributes.get('result') != 'Passed' or int(attributes.get('total', 0)) <= 0:
                    report_error = 'The requested test report did not contain a nonempty Passed run.'
            except Exception as error:
                report_error = 'Missing or unreadable test report: '+repr(error)
            if report_error:
                receipt['test_report_error'] = report_error
        if receipt.get('exit') == 0 and (receipt['process_health']['result'] != 'Passed' or report_error):
            receipt['exit'] = 126
        (output/'receipt.json').write_text(json.dumps(receipt, indent=2), encoding='utf-8')
    return receipt


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ['unity', 'project', 'tooling', 'output']:
        parser.add_argument('--'+name, type=Path, required=True)
    parser.add_argument('--timeout', type=int, default=1200)
    parser.add_argument('arguments', nargs=argparse.REMAINDER)
    args = parser.parse_args()
    extra = args.arguments[1:] if args.arguments[:1] == ['--'] else args.arguments
    receipt = run(args.unity, args.project, args.tooling, args.output, extra, args.timeout)
    print(json.dumps({'exit': receipt['exit'], 'seconds': receipt['seconds'], 'output': str(args.output)}))
    return receipt['exit']


if __name__ == '__main__':
    try:
        sys.exit(main())
    except Exception as error:
        print(type(error).__name__+': '+str(error), file=sys.stderr)
        sys.exit(1)
