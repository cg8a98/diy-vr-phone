#!/usr/bin/env python3
"""Self-test of check-apk-manifest.py (no APK or Android SDK needed). CI runs it before the real check."""
import importlib.util
import os

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location('check', os.path.join(HERE, 'check-apk-manifest.py'))
check = importlib.util.module_from_spec(spec)
spec.loader.exec_module(check)

ANDROID = 'http://schemas.android.com/apk/res/android'
TREE = '''  E: manifest (line=2)
      E: uses-permission (line=3)
        A: %(a)s:name(0x01010003)="android.permission.CAMERA" (Raw: "android.permission.CAMERA")
      E: permission (line=4)
        A: %(a)s:name(0x01010003)="only.defined" (Raw: "only.defined")
      E: application (line=5)
          E: service (line=6)
            A: %(a)s:name(0x01010003)="a.Listener" (Raw: "a.Listener")
            A: %(a)s:permission(0x01010006)="a.BIND" (Raw: "a.BIND")
''' % {'a': ANDROID}


def problems(*lines):
    return check.check(check.parse_manifest(TREE), list(lines))


assert problems('require permission android.permission.CAMERA', 'require service a.Listener permission=a.BIND',
                'forbid permission android.permission.RECORD_AUDIO', '# comment', '') == []
assert 'missing' in problems('require provider a.Provider')[0]
assert 'guarded' in problems('require service a.Listener permission=other')[0]
assert 'NOT' in problems('forbid permission android.permission.CAMERA')[0]
assert problems('require permission only.defined')  # defining a permission is not holding it
assert problems('nonsense line here')
print('manifest check self-test OK')
