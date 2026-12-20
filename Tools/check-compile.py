#!/usr/bin/env python3
"""Compiles every assembly (.asmdef) of the project the way Unity does, without opening Unity.

  python3 Tools/check-compile.py            all variants
  python3 Tools/check-compile.py editor     only the named variants (editor, android, ios, webgl)

For the Editor, Android, iOS and WebGL define sets, each assembly is compiled on its own, against only the
assemblies named in its .asmdef plus Unity's own. That catches a missing assembly reference, Unity types used
in an assembly marked noEngineReferences, and ordinary compile errors. It does not run Unity, so import
settings, scenes, Play Mode and the Test Runner are not checked.

Needs Mono's `csc` (https://www.mono-project.com). Set UNITY_EDITOR_APP if Unity is installed elsewhere.
Unity packages that are not shipped as DLLs (for example Unity.InputSystem) can be stubbed with a few
declarations in Tools/stubs/<AssemblyName>/*.cs; the stub is compiled first and used as that assembly.
"""
import glob
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
UNITY_APP = os.environ.get('UNITY_EDITOR_APP', '/Applications/Unity/Hub/Editor/6000.6.7f1/Unity.app')
SCRIPTING = os.path.join(UNITY_APP, 'Contents/Resources/Scripting')
NETSTANDARD = os.path.join(SCRIPTING, 'NetStandard/ref/2.1.0/netstandard.dll')
MSCORLIB_SHIM = os.path.join(SCRIPTING, 'NetStandard/compat/2.1.0/shims/netfx/mscorlib.dll')
NUNIT = os.path.join(UNITY_APP, 'Contents/Resources/PackageManager/BuiltInPackages/com.unity.ext.nunit/net472/unity-custom/nunit.framework.dll')
ENGINE_DLLS = sorted(glob.glob(os.path.join(SCRIPTING, 'Managed/UnityEngine/UnityEngine.*Module.dll')))
EDITOR_DLL = os.path.join(SCRIPTING, 'Managed/UnityEngine/UnityEditor.CoreModule.dll')
STUBS = os.path.join(ROOT, 'Tools', 'stubs')
TEST_ASSEMBLIES = ('UnityEngine.TestRunner', 'UnityEditor.TestRunner')
NOWARN = '0649,0414,0169,1701,1702'

# name, scripting defines, platform names used by "includePlatforms" / "excludePlatforms", is the Editor
VARIANTS = [
    ('editor', ['UNITY_EDITOR', 'UNITY_STANDALONE', 'UNITY_STANDALONE_OSX', 'UNITY_INCLUDE_TESTS'], ['Editor', 'macOSStandalone'], True),
    ('android', ['UNITY_ANDROID'], ['Android'], False),
    ('ios', ['UNITY_IOS'], ['iOS'], False),
    ('webgl', ['UNITY_WEBGL'], ['WebGL'], False),
]


def ignored(name):
    return name.startswith('.') or name.endswith('~')


def read_guid(path):
    try:
        with open(path + '.meta', encoding='utf-8') as handle:
            match = re.search(r'^guid: ([0-9a-f]{32})', handle.read(), re.M)
            return match.group(1) if match else None
    except OSError:
        return None


def find_assemblies():
    found = []
    for base in ('Assets', 'Packages'):
        for current, dirs, files in os.walk(os.path.join(ROOT, base)):
            dirs[:] = sorted(d for d in dirs if not ignored(d))
            for name in sorted(files):
                if name.endswith('.asmdef'):
                    path = os.path.join(current, name)
                    with open(path, encoding='utf-8-sig') as handle:
                        data = json.load(handle)
                    found.append({'name': data['name'], 'dir': current, 'data': data, 'guid': read_guid(path)})
    return found


def sources_of(assembly):
    """Scripts of an assembly: its folder and subfolders, except subfolders that have their own .asmdef."""
    files = []
    for current, dirs, names in os.walk(assembly['dir']):
        dirs[:] = sorted(d for d in dirs if not ignored(d) and not glob.glob(os.path.join(current, d, '*.asmdef')))
        files += [os.path.join(current, n) for n in sorted(names) if n.endswith('.cs')]
    return files


def is_test_assembly(data):
    return 'TestAssemblies' in data.get('optionalUnityReferences', []) or any(r in TEST_ASSEMBLIES for r in data.get('references', []))


def applies(data, platform_names, defines):
    include, exclude = data.get('includePlatforms', []), data.get('excludePlatforms', [])
    if include and not any(p in include for p in platform_names):
        return False
    if any(p in exclude for p in platform_names):
        return False
    for constraint in data.get('defineConstraints', []):
        wanted = not constraint.startswith('!')
        if (constraint.lstrip('!') in defines) != wanted:
            return False
    return True


def run_csc(csc, work, name, files, refs, defines):
    out_dll = os.path.join(work, name + '.dll')
    rsp = os.path.join(work, name + '.rsp')
    lines = ['-langversion:9', '-target:library', '-out:"%s"' % out_dll, '-nowarn:' + NOWARN, '-define:' + ';'.join(defines)]
    lines += ['-r:"%s"' % r for r in refs] + ['"%s"' % f for f in files]
    with open(rsp, 'w', encoding='utf-8') as handle:
        handle.write('\n'.join(lines) + '\n')
    # -noconfig must be on the command line (it is ignored inside a response file): without it Mono adds its own
    # System.* references and the check would no longer match Unity's netstandard 2.1 API surface.
    result = subprocess.run([csc, '-nologo', '-noconfig', '-nostdlib', '@' + rsp], capture_output=True, text=True)
    return result.returncode == 0, (result.stdout + result.stderr).strip(), out_dll


def main():
    csc = shutil.which('csc') or '/Library/Frameworks/Mono.framework/Versions/Current/Commands/csc'
    if not os.path.exists(csc) or not os.path.exists(NETSTANDARD):
        print("Cannot find Mono's csc or Unity's reference assemblies (set UNITY_EDITOR_APP).")
        return 2
    assemblies = find_assemblies()
    by_name = {a['name']: a for a in assemblies}
    by_guid = {a['guid']: a for a in assemblies if a['guid']}
    failures = 0

    # Scripts that belong to no assembly would go to Assembly-CSharp; this project keeps none.
    owned = {f for a in assemblies for f in sources_of(a)}
    for base in ('Assets', 'Packages'):
        for current, dirs, names in os.walk(os.path.join(ROOT, base)):
            dirs[:] = [d for d in dirs if not ignored(d)]
            for name in names:
                path = os.path.join(current, name)
                if name.endswith('.cs') and path not in owned:
                    print('warning: script without an assembly (.asmdef): ' + os.path.relpath(path, ROOT))

    wanted = sys.argv[1:]
    for variant, defines, platform_names, is_editor in VARIANTS:
        if wanted and variant not in wanted:
            continue
        print('== ' + variant)
        work = tempfile.mkdtemp(prefix='check-compile-')
        built = {}   # assembly name -> dll path

        def engine_refs():
            return [NETSTANDARD] + ENGINE_DLLS + ([EDITOR_DLL] if is_editor else [])

        def build(name, visiting=()):
            nonlocal failures
            if name in built:
                return built[name]
            if name in visiting:
                print('   FAIL  circular assembly references: ' + ' -> '.join(visiting + (name,)))
                failures += 1
                return None
            assembly = by_name.get(name)
            if assembly is None:
                return None
            data = assembly['data']
            refs = [NETSTANDARD] if data.get('noEngineReferences') else engine_refs()
            if is_test_assembly(data):
                refs += [NUNIT, MSCORLIB_SHIM]
            for ref in data.get('references', []):
                target = by_guid.get(ref[5:].lower()) if ref.startswith('GUID:') else by_name.get(ref)
                if target is not None:
                    dll = build(target['name'], visiting + (name,))
                    if dll is None:
                        built[name] = None
                        return None
                    refs.append(dll)
                elif ref in TEST_ASSEMBLIES:
                    continue
                elif os.path.isdir(os.path.join(STUBS, ref)):
                    stub = os.path.join(STUBS, ref)
                    if ref not in built:
                        ok, text, dll = run_csc(csc, work, ref, sorted(glob.glob(os.path.join(stub, '*.cs'))), engine_refs(), defines)
                        built[ref] = dll if ok else None
                        if not ok:
                            print('   FAIL  stub ' + ref + '\n' + text)
                            failures += 1
                    if built[ref] is None:
                        built[name] = None
                        return None
                    refs.append(built[ref])
                else:
                    print('   FAIL  %s: unknown assembly reference "%s" (add a stub in Tools/stubs/%s/ if it is a Unity package)' % (name, ref, ref))
                    failures += 1
                    built[name] = None
                    return None
            files = sources_of(assembly)
            if not files:
                built[name] = None
                return None
            ok, text, dll = run_csc(csc, work, name, files, refs, defines)
            for line in text.splitlines():
                if 'warning CS' in line:
                    print('   warn  ' + line.replace(ROOT + os.sep, ''))
            if ok:
                print('   ok    %s (%d files)' % (name, len(files)))
                built[name] = dll
            else:
                print('   FAIL  %s (%d files)' % (name, len(files)))
                for line in text.splitlines():
                    if 'error' in line:
                        print('         ' + line.replace(ROOT + os.sep, ''))
                failures += 1
                built[name] = None
            return built[name]

        for assembly in assemblies:
            if applies(assembly['data'], platform_names, defines):
                build(assembly['name'])
        shutil.rmtree(work, ignore_errors=True)

    print('FAILED: %d assembly build(s) failed.' % failures if failures else 'All assemblies compile in every variant.')
    return 1 if failures else 0


if __name__ == '__main__':
    sys.exit(main())
