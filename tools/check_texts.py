#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-2.0-only
"""The texts of the window: both languages have the same keys, nothing is
empty, the {0} places agree, every key the pages name is there, and no key is
left over. Also: no em or en dash."""
import glob
import os
import re
import sys
import xml.etree.ElementTree as ET

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'src')
STRINGS = os.path.join(ROOT, 'RockchipTools.App', 'Strings')
# Keys made at run time: Prefix_<code>.
MADE = re.compile(r'^(Name|State|Note|Step|Error|Wifi|Zone|Wait|Why|AskOff|Part|Text|Prepare|Group)_')


def read(language, name):
    root = ET.parse(os.path.join(STRINGS, language, name)).getroot()
    out = {}
    for d in root.iter('data'):
        key = d.get('name')
        if key in out:
            yield_error(f'{language}/{name}: {key} twice')
        out[key] = d.find('value').text or ''
    return out


errors = []


def yield_error(text):
    errors.append(text)


names = sorted(os.path.basename(f) for f in glob.glob(os.path.join(STRINGS, 'en-US', '*.resw')))
if names != sorted(os.path.basename(f) for f in glob.glob(os.path.join(STRINGS, 'zh-Hans', '*.resw'))):
    yield_error('the two languages have different files')
code = ''
for ext in ('xaml', 'cs'):
    for f in glob.glob(os.path.join(ROOT, '**', '*.' + ext), recursive=True):
        with open(f, encoding='utf-8-sig') as h:
            code += h.read()
uids = set(re.findall(r'x:Uid="/(\w+)/(\w+)"', code))
used = set()
for name in names:
    page = name[:-5]
    en, zh = read('en-US', name), read('zh-Hans', name)
    for key in sorted(set(en) ^ set(zh)):
        yield_error(f'{name}: {key} in one language only')
    for key in sorted(set(en) & set(zh)):
        if not en[key].strip() or not zh[key].strip():
            yield_error(f'{name}: {key} is empty')
        if set(re.findall(r'\{\d\}', en[key])) != set(re.findall(r'\{\d\}', zh[key])):
            yield_error(f'{name}: {key} has other places in the two languages')
        if re.search('[\u2013\u2014]', en[key] + zh[key]):
            yield_error(f'{name}: {key} has a dash')
        uid = key.split('.')[0]
        if '.' in key:
            used.add((page, uid))
            if (page, uid) not in uids:
                yield_error(f'{name}: {key} is not used')
        elif not MADE.match(key) and f'"{key}"' not in code:
            yield_error(f'{name}: {key} is not used')
for page, uid in sorted(uids - used):
    yield_error(f'/{page}/{uid} has no text')
# Every error code the program can give has a text.
texts = read('en-US', 'Updates.resw')
npu = read('en-US', 'Npu.resw')
for c in sorted(set(re.findall(r'UpdateException\("(\w+)"', code))):
    if not c.startswith('firmware_') and 'Error_' + c not in texts and 'Error_' + c not in npu and c not in ('bad_transfer', 'bad_item', 'bad_signature', 'internal'):
        yield_error(f'Updates.resw: no Error_{c}')
# And every reason of the driver package that is passed on.
known = re.search(r'string\[\] Known =\s*\[(.*?)\];', code, re.S).group(1)
for c in re.findall(r'"(\w+)"', known):
    if 'Error_pkg_' + c not in texts:
        yield_error(f'Updates.resw: no Error_pkg_{c}')
card = read('en-US', 'OtherBoard.resw')
for enum, prefix in (('OtherBoardView', 'Text_'), ('PartState', 'Part_')):
    body = re.sub(r'//.*', '', re.search(r'enum %s\s*\{(.*?)\}' % enum, code, re.S).group(1))
    for v in re.findall(r'\w+', body):
        if v != 'None' and prefix + v not in card:
            yield_error(f'OtherBoard.resw: no {prefix}{v}')
zones = read('en-US', 'Zones.resw')
with open(os.path.join(ROOT, 'RockchipTools.Core', 'ZoneNames.cs'), encoding='utf-8') as h:
    for p in sorted(set(re.findall(r'= "(\w+)",', h.read()))):
        if 'Zone_' + p not in zones:
            yield_error(f'Zones.resw: no Zone_{p}')
for e in errors:
    print('error:', e)
print(f'{len(names)} files, {len(uids)} places in the pages, {len(errors)} errors')
sys.exit(1 if errors else 0)
