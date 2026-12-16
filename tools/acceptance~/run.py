"""Run the Bootstrapper acceptance probes in an isolated, locally copied Unity project."""
from pathlib import Path
import sys
import argparse
import json
import shutil


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--project', type=Path, required=True)
    parser.add_argument('--unity', type=Path, required=True)
    parser.add_argument('--case', choices=['targets', 'addressables', 'template', 'sandbox', 'settings'], required=True)
    parser.add_argument('--timeout', type=int, default=600)
    parser.add_argument('--tooling', type=Path, required=True, help='Verified pinned UPM checkout or bundle')
    args = parser.parse_args()
    sys.path.insert(0, str(args.tooling.resolve() / 'tools'))
    from riseon.unity_process import run_unity
    project = args.project.resolve()
    root = Path(__file__).resolve().parents[2]
    if project == root or root in project.parents:
        raise ValueError('Use an isolated project outside the package repository.')
    manifest = json.loads((project/'Packages/manifest.json').read_text(encoding='utf-8-sig'))
    location = manifest['dependencies']['com.riseon.bootstrap']
    if not location.startswith('file:'):
        raise ValueError('Use a sandbox with a local package copy.')
    package = (project/'Packages'/location[5:]).resolve()
    if project not in package.parents:
        raise ValueError('The Bootstrapper package must be copied inside the isolated project.')
    if args.timeout <= 0:
        raise ValueError('Use a positive timeout.')
    cases = {
        'targets': [('PlayerCompileProbe', 'Run'), ('PlayerCompileProbe', 'Run', '-bootIOS')],
        'addressables': [('AddressablesProbe', 'Run')],
        'template': [('TemplateProbe', 'Generate'), ('TemplateProbe', 'Verify')],
        'sandbox': [('SandboxCompileProbe', 'Run')],
        'settings': [('BootBatchProbe', 'Run')],
    }
    steps = cases[args.case]
    scripts = {step[0] + '.cs' for step in steps}
    editor = project/'Assets/Editor'
    editor.mkdir(parents=True, exist_ok=True)
    for name in scripts:
        shutil.copy2(Path(__file__).with_name(name), editor/name)
    for index, step in enumerate(steps):
        log = project.parent/(project.name+'-'+args.case+'-'+str(index)+'.log')
        flags = ['-batchmode', '-job-worker-count', '2',
                 '-force-d3d11' if args.case == 'settings' else '-nographics',
                 '-projectPath', str(project), '-executeMethod', step[0]+'.'+step[1], *step[2:]]
        code = run_unity(args.unity, flags, log, args.timeout, cwd=project)
        print(json.dumps({'case': args.case, 'method': step[0]+'.'+step[1], 'exit': code, 'log': str(log)}), flush=True)
        if code:
            raise SystemExit(code)


if __name__ == '__main__':
    main()
