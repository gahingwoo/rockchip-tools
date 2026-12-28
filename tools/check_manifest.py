#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-2.0-only
"""check_manifest.py RockchipTools.exe: the manifest inside the published
program says PerMonitorV2, true/pm for older Windows, and Windows 10. Without
it Windows stretches the window, and every text is blurred (0.1.0)."""
import re
import sys
import xml.etree.ElementTree as ET

SMI = '{http://schemas.microsoft.com/SMI/%d/WindowsSettings}'
WANT = {
    SMI % 2016 + 'dpiAwareness': 'PerMonitorV2',
    SMI % 2005 + 'dpiAware': 'true/pm',
}
WINDOWS_10 = '{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}'

with open(sys.argv[1], 'rb') as f:
    data = f.read()
found = re.findall(rb'<assembly\b.*?</assembly>', data, re.S)
if len(found) != 1:
    sys.exit(f'{sys.argv[1]}: {len(found)} manifests, not 1')
root = ET.fromstring(found[0])
bad = []
for tag, value in WANT.items():
    texts = [(e.text or '').strip() for e in root.iter(tag)]
    if len(texts) != 1 or texts[0].split(',')[0].lower() != value.lower():
        bad.append(f'{tag}: {texts}, not {value}')
if WINDOWS_10 not in [e.get('Id') for e in root.iter() if e.tag.endswith('}supportedOS')]:
    bad.append('no supportedOS of Windows 10')
if not any(e.tag.endswith('}activatableClass') for e in root.iter()):
    bad.append('the classes of the Windows App SDK are gone')
if bad:
    sys.exit(f'{sys.argv[1]}: ' + '; '.join(bad))
print(f'{sys.argv[1]}: the manifest is right')
