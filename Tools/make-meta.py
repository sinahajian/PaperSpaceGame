#!/usr/bin/env python3
"""Helper for Unity .meta files (Python 3, standard library only).

  python3 Tools/make-meta.py <path> [<path> ...]   create the missing .meta files for these files and folders
  python3 Tools/make-meta.py --check               report missing metas, left-over metas and duplicate GUIDs

Unity makes metas by itself when it opens the project. Use this for files that need a stable GUID before
Unity runs (a scene that refers to a script), and run --check after deleting files: a .meta whose file is
gone must be deleted too.
"""
import os
import re
import sys
import uuid

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))

HEADER = 'fileFormatVersion: 2\nguid: {guid}\n'
COMMON = '  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
TEMPLATES = {
    'folder': HEADER + 'folderAsset: yes\nDefaultImporter:\n' + COMMON,
    '.cs': HEADER + 'MonoImporter:\n  externalObjects: {{}}\n  serializedVersion: 2\n  defaultReferences: []\n'
                    '  executionOrder: 0\n  icon: {{instanceID: 0}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n',
    '.asmdef': HEADER + 'AssemblyDefinitionImporter:\n' + COMMON,
    '.unity': HEADER + 'DefaultImporter:\n' + COMMON,
}
for text_ext in ('.md', '.txt', '.json', '.xml', '.csv', '.yaml', '.yml', '.bytes'):
    TEMPLATES[text_ext] = HEADER + 'TextScriptImporter:\n' + COMMON


def unity_ignores(name):
    return name.startswith('.') or name.endswith('~') or name.lower() == 'cvs' or name.endswith('.tmp')


def asset_roots():
    roots = [os.path.join(ROOT, 'Assets')]
    packages = os.path.join(ROOT, 'Packages')
    if os.path.isdir(packages):
        for name in sorted(os.listdir(packages)):
            folder = os.path.join(packages, name)
            if os.path.isfile(os.path.join(folder, 'package.json')):
                roots.append(folder)
    return [r for r in roots if os.path.isdir(r)]


def walk(root):
    """Yield every importable file and folder below root (not root itself)."""
    for current, dirs, files in os.walk(root):
        dirs[:] = sorted(d for d in dirs if not unity_ignores(d))
        for name in dirs:
            yield os.path.join(current, name), True
        for name in sorted(files):
            if not unity_ignores(name) and not name.endswith('.meta'):
                yield os.path.join(current, name), False


def read_guid(meta_path):
    with open(meta_path, encoding='utf-8') as handle:
        for line in handle:
            match = re.match(r'guid:\s*([0-9a-fA-F]{32})\s*$', line)
            if match:
                return match.group(1).lower()
    return None


def check():
    problems, guids, files, metas = [], {}, 0, 0
    for root in asset_roots():
        for path, _ in walk(root):
            files += 1
            if not os.path.exists(path + '.meta'):
                problems.append('missing meta: ' + os.path.relpath(path, ROOT))
        for current, dirs, names in os.walk(root):
            dirs[:] = [d for d in dirs if not unity_ignores(d)]
            for name in names:
                if not name.endswith('.meta') or unity_ignores(name[:-5]):
                    continue
                metas += 1
                meta = os.path.join(current, name)
                if not os.path.exists(meta[:-5]):
                    problems.append('left-over meta (delete it): ' + os.path.relpath(meta, ROOT))
                guid = read_guid(meta)
                if guid is None:
                    problems.append('meta without guid: ' + os.path.relpath(meta, ROOT))
                elif guid in guids:
                    problems.append('duplicate guid %s: %s and %s' % (guid, guids[guid], os.path.relpath(meta, ROOT)))
                else:
                    guids[guid] = os.path.relpath(meta, ROOT)
    for line in problems:
        print(line)
    print(('FAILED: %d problem(s). ' % len(problems) if problems else 'OK: ') + '%d files and folders, %d metas.' % (files, metas))
    return 1 if problems else 0


def create(paths):
    roots = asset_roots()
    created = 0
    for given in paths:
        target = os.path.abspath(given)
        if not os.path.exists(target):
            print('not found: ' + given)
            return 1
        if not any(target == r or target.startswith(r + os.sep) for r in roots):
            print('not inside Assets/ or an embedded package: ' + given)
            return 1
        items = [(target, os.path.isdir(target))]
        if os.path.isdir(target):
            items += list(walk(target))
        for path, is_dir in items:
            if path in roots or os.path.exists(path + '.meta'):
                continue
            kind = 'folder' if is_dir else os.path.splitext(path)[1].lower()
            if kind not in TEMPLATES:
                print('skipped (Unity will create it): ' + os.path.relpath(path, ROOT))
                continue
            with open(path + '.meta', 'w', encoding='utf-8', newline='\n') as handle:
                handle.write(TEMPLATES[kind].format(guid=uuid.uuid4().hex))
            created += 1
            print('created: ' + os.path.relpath(path, ROOT) + '.meta')
    print('%d meta file(s) created.' % created)
    return 0


if __name__ == '__main__':
    arguments = sys.argv[1:]
    if not arguments or arguments == ['--help'] or arguments == ['-h']:
        print(__doc__)
        sys.exit(0)
    sys.exit(check() if arguments == ['--check'] else create(arguments))
