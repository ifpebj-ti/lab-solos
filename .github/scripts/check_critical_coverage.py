"""Check branch coverage for an explicit critical-file inventory.

Each coverage input requires a sibling <name>.identity.json containing sha,
runId, runAttempt and sha256 of the input bytes. The CI must create these
sidecars in the producing jobs and supply the expected identity separately.
The target is criticalBranchesMinimumPercent from the versioned coverage
policy (.github/quality/coverage-policy.json by default, currently 90%).
Exit 0: both modules reach the target; 1: below target; 2: invalid policy
or evidence.
"""
from __future__ import annotations
import argparse
import hashlib
import json
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path, PurePosixPath

from coverage_policy import DEFAULT_POLICY_PATH, load_coverage_policy, meets_minimum

MODULES = ('frontend', 'backend')

def unique(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f'duplicate JSON field: {key}')
        result[key] = value
    return result

def read_json(data):
    return json.loads(data, object_pairs_hook=unique,
                      parse_constant=lambda x: (_ for _ in ()).throw(ValueError(f'invalid number: {x}')))

def count(covered, total, label):
    if type(covered) is not int or type(total) is not int or total < 0 or not 0 <= covered <= total:
        raise ValueError(f'invalid branch counts: {label}')
    return covered, total

def repo_path(path, root):
    if not isinstance(path, str) or not path or '\\' in path:
        raise ValueError(f'invalid path: {path!r}')
    pure = PurePosixPath(path)
    if pure.is_absolute() or any(p in ('.', '..') for p in path.split('/')) or ':' in path or pure.as_posix() != path:
        raise ValueError(f'unsafe or non-normalized path: {path}')
    resolved = (root / Path(path)).resolve()
    if not resolved.is_relative_to(root) or not resolved.is_file():
        raise ValueError(f'source missing or outside repository: {path}')
    return pure.as_posix()

def report_path(path, root):
    if not isinstance(path, str) or not path:
        raise ValueError('missing report path')
    candidate = Path(path.replace('\\', '/'))
    if not candidate.is_absolute():
        candidate = root / candidate
    candidate = candidate.resolve()
    try:
        return candidate.relative_to(root).as_posix()
    except ValueError:
        return None

def verified(path, expected):
    data = path.read_bytes()
    meta = read_json(Path(str(path) + '.identity.json').read_bytes())
    if not isinstance(meta, dict):
        raise ValueError(f'invalid identity: {path}')
    for key, value in expected.items():
        if type(meta.get(key)) is not type(value) or meta[key] != value:
            raise ValueError(f'identity mismatch ({key}): {path}')
    if meta.get('sha256') != hashlib.sha256(data).hexdigest():
        raise ValueError(f'digest mismatch: {path}')
    return data

def inventory(data, root):
    obj = read_json(data)
    if not isinstance(obj, dict) or not isinstance(obj.get('fluxos'), list) or not isinstance(obj.get('arquivos'), list):
        raise ValueError('invalid inventory')
    flows = [f.get('id') if isinstance(f, dict) else None for f in obj['fluxos']]
    if not flows or any(not isinstance(x, str) or not x for x in flows) or len(set(flows)) != len(flows):
        raise ValueError('invalid or duplicate flows')
    files = {}
    for item in obj['arquivos']:
        if not isinstance(item, dict) or item.get('modulo') not in MODULES:
            raise ValueError('invalid inventory module')
        name = repo_path(item.get('caminho'), root)
        module = item['modulo']
        prefix = 'frontend/src/' if module == 'frontend' else 'backend/LabSolos-Server-DotNet8/'
        if not name.startswith(prefix) or name in files:
            raise ValueError(f'duplicate or mismatched source: {name}')
        item_flows = item.get('fluxos')
        if not isinstance(item_flows, list) or not item_flows or len(set(item_flows)) != len(item_flows) or any(x not in flows for x in item_flows):
            raise ValueError(f'invalid flows: {name}')
        if not isinstance(item.get('testes'), list) or not item['testes'] or not isinstance(item.get('justificativa'), str) or not item['justificativa'].strip():
            raise ValueError(f'missing tests or rationale: {name}')
        if 'coberturaRamos' in item:
            branch_applicability = item['coberturaRamos']
            if (
                module != 'backend'
                or not isinstance(branch_applicability, dict)
                or set(branch_applicability) != {'status', 'justificativa'}
                or branch_applicability.get('status') != 'nao-aplicavel'
                or not isinstance(branch_applicability.get('justificativa'), str)
                or not branch_applicability['justificativa'].strip()
            ):
                raise ValueError(f'invalid branch applicability declaration: {name}')
        files[name] = item
    if not files or any(not any(v['modulo'] == module for v in files.values()) for module in MODULES):
        raise ValueError('inventory requires both modules')
    return flows, files

def frontend(data, root, files):
    summary = read_json(data)
    if not isinstance(summary, dict):
        raise ValueError('invalid V8 summary')
    found = {}
    for name, entry in summary.items():
        if name == 'total':
            continue
        source = report_path(name, root)
        if source not in files or files[source]['modulo'] != 'frontend':
            continue
        if source in found:
            raise ValueError(f'duplicate coverage source: {source}')
        branches = entry.get('branches') if isinstance(entry, dict) else None
        if not isinstance(branches, dict):
            raise ValueError(f'missing branches: {source}')
        found[source] = count(branches.get('covered'), branches.get('total'), source)
    return found

def backend(data, root, files):
    if b'<!DOCTYPE' in data.upper() or b'<!ENTITY' in data.upper():
        raise ValueError('DTD and entity declarations are forbidden')
    document = ET.fromstring(data)
    if document.tag != 'coverage':
        raise ValueError('invalid Cobertura root')
    sources = [(x.text or '').strip() for x in document.findall('./sources/source')]
    seen = {}
    present = set()
    for element in document.findall('.//class'):
        name = element.get('filename')
        if not name:
            raise ValueError('class missing filename')
        candidates = {report_path(name, root)}
        if not Path(name).is_absolute():
            candidates |= {report_path(str(Path(source) / name), root) for source in sources if source}
        candidates = {x for x in candidates if x in files and files[x]['modulo'] == 'backend'}
        if len(candidates) > 1:
            raise ValueError(f'ambiguous Cobertura path: {name}')
        if not candidates:
            continue
        source = next(iter(candidates)); present.add(source)
        for line in element.findall('./lines/line'):
            flag = line.get('branch', 'false').lower()
            if flag not in ('true', 'false'):
                raise ValueError(f'invalid branch flag: {source}')
            if flag == 'false':
                if line.get('condition-coverage') is not None or line.find('conditions') is not None:
                    raise ValueError(f'non-branch line has conditions: {source}')
                continue
            number = line.get('number', '')
            if not number.isdigit() or int(number) <= 0:
                raise ValueError(f'invalid branch line: {source}')
            key = (source, int(number))
            if key in seen:
                raise ValueError(f'ambiguous duplicate branch line: {source}:{number}')
            value = line.get('condition-coverage', '')
            match = re.fullmatch(r'\s*(\d+(?:\.\d+)?)%\s*\((\d+)/(\d+)\)\s*', value)
            if not match:
                raise ValueError(f'invalid branch coverage: {source}:{number}')
            covered, total = count(int(match[2]), int(match[3]), source)
            if total == 0 or float(match[1]) > 100 or abs(float(match[1]) - 100 * covered / total) > 1:
                raise ValueError(f'inconsistent branch coverage: {source}:{number}')
            seen[key] = (covered, total)
    result = {source: (0, 0) for source in present}
    for (source, _), (covered, total) in seen.items():
        a, b = result[source]; result[source] = (a + covered, b + total)
    return result

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ('root', 'inventory', 'frontend', 'backend'):
        parser.add_argument('--' + key, type=Path, required=True)
    parser.add_argument('--sha', required=True)
    parser.add_argument('--run-id', type=int, required=True)
    parser.add_argument('--run-attempt', type=int, required=True)
    parser.add_argument('--policy', type=Path, default=DEFAULT_POLICY_PATH)
    args = parser.parse_args()
    try:
        try:
            minimum_percent = load_coverage_policy(args.policy).critical_branches_minimum_percent
        except ValueError as error:
            raise ValueError(f'coverage policy invalid: {error}') from error
        if not re.fullmatch(r'[0-9a-f]{40}', args.sha) or args.run_id <= 0 or args.run_attempt <= 0:
            raise ValueError('invalid expected identity')
        root = args.root.resolve(strict=True)
        flows, files = inventory(args.inventory.read_bytes(), root)
        identity = {'sha': args.sha, 'runId': args.run_id, 'runAttempt': args.run_attempt}
        front = frontend(verified(args.frontend, identity), root, files)
        back = backend(verified(args.backend, identity), root, files)
        results = {**front, **back}
        for source in files:
            if source not in results:
                raise ValueError(f'missing coverage for source: {source}')
            branchless = 'coberturaRamos' in files[source]
            if results[source][1] == 0 and not branchless:
                raise ValueError(f'zero branch denominator: {source}')
            if results[source][1] > 0 and branchless:
                raise ValueError(f'branch coverage measured for source declared not applicable: {source}')
        modules = {}
        flow_results = {f: {} for f in flows}
        file_results = {}
        passed = True
        for module in MODULES:
            selected = [x for x in files if files[x]['modulo'] == module]
            covered = sum(results[x][0] for x in selected)
            total = sum(results[x][1] for x in selected)
            if total <= 0:
                raise ValueError(f'zero branch denominator: {module}')
            passed &= meets_minimum(covered, total, minimum_percent)
            modules[module] = {'branches': {'covered': covered, 'total': total}, 'percent': covered * 100 / total}
            for flow in flows:
                flow_files = [x for x in selected if flow in files[x]['fluxos']]
                if flow_files:
                    flow_results[flow][module] = {'covered':sum(results[x][0] for x in flow_files), 'total':sum(results[x][1] for x in flow_files)}
            for source in selected:
                c, t = results[source]
                file_result = {'module': module, 'covered': c, 'total': t, 'percent': c * 100 / t if t else None}
                if t == 0:
                    file_result['status'] = 'nao-aplicavel'
                file_results[source] = file_result
        print(json.dumps({'identidade': identity, 'origem': {'frontend': str(args.frontend), 'backend': str(args.backend)}, 'modulos': modules, 'fluxos': flow_results, 'arquivos': file_results}, ensure_ascii=False, indent=2))
        return 0 if passed else 1
    except (OSError, ValueError, TypeError, KeyError, ET.ParseError, RecursionError) as error:
        print(f'critical coverage invalid: {error}', file=sys.stderr)
        return 2

if __name__ == '__main__':
    sys.exit(main())
