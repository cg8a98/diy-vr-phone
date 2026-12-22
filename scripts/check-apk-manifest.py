#!/usr/bin/env python3
"""Checks an APK's merged manifest against scripts/apk-manifest-expected.txt.

Usage: check-apk-manifest.py <aapt2> <apk> <expected list>
"""
import re
import subprocess
import sys

KINDS = ('permission', 'activity', 'service', 'provider', 'receiver')


def parse_manifest(xmltree):
    """Reads `aapt2 dump xmltree` text into {(kind, name): guard permission or None}."""
    found = {}
    tag, attrs = None, {}

    def flush():
        if tag is None or 'name' not in attrs:
            return
        # <uses-permission> is what the app holds; a <permission> element only defines one.
        if tag in ('uses-permission', 'uses-permission-sdk-23'):
            found[('permission', attrs['name'])] = None
        elif tag in KINDS and tag != 'permission':
            found[(tag, attrs['name'])] = attrs.get('permission')

    for line in xmltree.splitlines():
        element = re.match(r'\s*E: ([\w-]+)', line)
        if element:
            flush()
            tag, attrs = element.group(1), {}
            continue
        attr = re.match(r'\s*A: (?:\S*:)?(name|permission)(?:\(0x[0-9a-fA-F]+\))?="([^"]*)"', line)
        if attr:
            attrs[attr.group(1)] = attr.group(2)
    flush()
    return found


def check(found, expected_lines):
    """Returns a list of readable problems (empty = all good)."""
    problems = []
    for number, raw in enumerate(expected_lines, 1):
        parts = raw.split('#')[0].split()
        if not parts:
            continue
        if len(parts) < 3 or parts[0] not in ('require', 'forbid') or parts[1] not in KINDS:
            problems.append('expected list line %d is not understood: %s' % (number, raw.strip()))
            continue
        rule, kind, name = parts[:3]
        present = (kind, name) in found
        if rule == 'forbid':
            if present:
                problems.append('%s %s must NOT be in the app (some library or plugin added it)' % (kind, name))
        elif not present:
            problems.append('%s %s is missing' % (kind, name))
        else:
            for option in parts[3:]:
                if option.startswith('permission=') and found[(kind, name)] != option[len('permission='):]:
                    problems.append('%s %s must be guarded by %s, it has %s'
                                    % (kind, name, option[len('permission='):], found[(kind, name)]))
    return problems


def main(argv):
    if len(argv) != 4:
        print(__doc__)
        return 2
    aapt2, apk, expected = argv[1:]
    tree = subprocess.run([aapt2, 'dump', 'xmltree', '--file', 'AndroidManifest.xml', apk],
                          check=True, capture_output=True, text=True).stdout
    found = parse_manifest(tree)
    with open(expected) as f:
        problems = check(found, f.read().splitlines())
    for problem in problems:
        print('::error::APK manifest: ' + problem)
    if problems:
        return 1
    print('APK manifest OK (%d permissions and components read)' % len(found))
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv))
