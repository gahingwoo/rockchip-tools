#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-2.0-only
"""Check cloud/control.json (docs/updates.md), or the file named.

The program leaves out what it does not know. The one file it reads must not
have such a thing. The names it knows come from RemoteControl.cs."""
import json
import os
import re
import sys
import unicodedata

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..')
CORE = os.path.join(ROOT, 'src', 'RockchipTools.Core', 'Update')
MAX_TEXT = 200
VERSION = re.compile(r'v?\d+\.\d+(\.\d+)?(-[0-9A-Za-z.-]+)?', re.A)
errors = []


def err(where, text):
    errors.append(f'{where}: {text}')


def known(name):
    """The words of a list in RemoteControl.cs."""
    code = ''
    for f in ('Products.cs', 'RemoteControl.cs'):
        with open(os.path.join(CORE, f), encoding='utf-8') as h:
            code += h.read()
    consts = dict(re.findall(r'const string (\w+) = "([^"]+)"', code))
    items = re.search(r'string\[\] %s = \[(.*?)\];' % name, code).group(1).split(',')
    items = [i.strip() for i in items]
    out = [i.strip('"') if '"' in i else consts[i.split('.')[-1]] for i in items if i != '.. Settings']
    if '.. Settings' in items:
        with open(os.path.join(ROOT, 'data', 'settings.json'), encoding='utf-8') as h:
            out += [s['id'] for s in json.load(h)['settings']]
    return out


def boards():
    """The names below "boards": those of Products.cs."""
    with open(os.path.join(CORE, 'Products.cs'), encoding='utf-8') as h:
        code = h.read()
    return re.findall(r'new\("(\w+)", "[^"]+", "RK\d+"', code) + re.findall(r'const string OtherRk\d+ = "(\w+)"', code)


def keys(where, o, need, may=()):
    if not isinstance(o, dict):
        err(where, 'must be an object')
        return False
    for k in sorted(set(need) - set(o)):
        err(where, f'"{k}" is missing')
    for k in sorted(set(o) - set(need) - set(may)):
        err(where, f'"{k}" is not known')
    return set(need) <= set(o)


def text(where, o):
    if not keys(where, o, ('en', 'zh-Hans')):
        return
    for lang in ('en', 'zh-Hans'):
        s = o[lang]
        if not isinstance(s, str) or not 1 <= len(s) <= MAX_TEXT:
            err(where, f'{lang} must have 1 to {MAX_TEXT} characters')
        elif s != ' '.join(s.split()) or any(unicodedata.category(c) in ('Cc', 'Cf', 'Cs') for c in s):
            err(where, f'{lang} must be one line without control or direction characters')
        elif re.search('[\u2013\u2014]', s):
            err(where, f'{lang} has a dash')
    if isinstance(o['zh-Hans'], str) and not re.search('[\u4e00-\u9fff]', o['zh-Hans']):
        err(where, 'zh-Hans has no Chinese text')


def version(where, v):
    if not isinstance(v, str) or not VERSION.fullmatch(v):
        err(where, f'{v!r} is not a version')


def once(pairs):
    names = [k for k, _ in pairs]
    for k in sorted({k for k in names if names.count(k) > 1}):
        err('-', f'"{k}" twice in one object')
    return dict(pairs)


def check(doc):
    if not keys('-', doc, ('schema', 'withdrawn', 'closed', 'notice'), ('open', 'boards')):
        return
    if doc['schema'] != 1 or isinstance(doc['schema'], bool):
        err('-', 'schema must be 1')
    lists('', doc, known('ClosedByDefault'))
    if 'boards' in doc and not isinstance(doc['boards'], dict):
        err('boards', 'must be an object')
    elif 'boards' in doc:
        for board, own in doc['boards'].items():
            if board not in boards():
                err('boards', f'no board {board!r}, only {", ".join(boards())}')
            elif keys(f'boards {board}', own, (), ('withdrawn', 'closed', 'open')):
                if not own:
                    err(f'boards {board}', 'says nothing')
                # a board may open what is closed for all
                lists(f'boards {board} ', own, known('KnownFunctions'))
    n = doc['notice']
    if n is not None and keys('notice', n, ('id', 'text'), ('url',)):
        if not isinstance(n['id'], str) or not re.fullmatch('[a-z0-9-]{1,40}', n['id']):
            err('notice', 'id must be a-z, 0-9 and -, up to 40')
        text('notice text', n['text'])
        if 'url' in n and (not isinstance(n['url'], str) or '..' in n['url'] or
                           not re.fullmatch(r'https://github\.com/gahingwoo/[A-Za-z0-9._/#-]+', n['url'])):
            err('notice', 'url must begin with https://github.com/gahingwoo/')


def lists(at, doc, can_open):
    for name, field, words in (('withdrawn', 'product', known('KnownProducts')), ('closed', 'function', known('KnownFunctions')),
                               ('open', 'function', can_open)):
        # keys() has asked for the ones that have to be there
        if name not in doc:
            continue
        if not isinstance(doc[name], list) or len(doc[name]) > 100:
            err(at + name, 'must be a list of up to 100')
            continue
        seen = set()
        for i, e in enumerate(doc[name], 1):
            where = f'{at}{name} {i}'
            need, may = {'withdrawn': ((field, 'version', 'reason'), ()), 'closed': ((field, 'reason'), ('below',)), 'open': ((field,), ('from',))}[name]
            if not keys(where, e, need, may):
                continue
            if e[field] not in words:
                err(where, f'no {field} {e[field]!r}, only {", ".join(words)}')
            for k in ('version', 'below', 'from'):
                if k in e:
                    version(where, e[k])
            me = str((e[field], e.get('version')))
            if me in seen:
                err(where, 'is there twice')
            seen.add(me)
            if 'reason' in need:
                text(where + ' reason', e['reason'])


def main():
    file = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, 'cloud', 'control.json')
    with open(file, 'rb') as f:
        raw = f.read()
    if len(raw) > 65536:
        err('-', 'the program reads up to 64 KB')
    try:
        check(json.loads(raw.decode('utf-8'), object_pairs_hook=once))
    except ValueError as e:
        err('-', f'not valid JSON: {e}')
    for e in errors:
        print('error:', e)
    print(f'{os.path.relpath(file)}: {len(errors)} errors')
    return 1 if errors else 0


if __name__ == '__main__':
    sys.exit(main())
