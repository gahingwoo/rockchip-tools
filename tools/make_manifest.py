#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-2.0-only
"""Write and sign updates.json, the list of releases Rockchip Tools believes
from any mirror (docs/updates.md).

  make_manifest.py --out DIR --key PRIVATE.pem
  make_manifest.py --new-key PRIVATE.pem

The releases and the SHA-256 of their files come from api.github.com. The
private key is an ECDSA P-256 key and never belongs into a repository;
--new-key makes one and prints the line for TrustedKeys.cs. Needs openssl.
"""
import argparse
import base64
import datetime
import json
import os
import subprocess
import sys
import urllib.request

REPOS = [
    'gahingwoo/rockchip-tools', 'gahingwoo/woa-rockchip', 'gahingwoo/charsiu-desktop',
    'gahingwoo/edk2-rk3576', 'gahingwoo/edk2-rk3588', 'gahingwoo/quartz64_uefi',
]


def releases(repo):
    req = urllib.request.Request(
        'https://api.github.com/repos/%s/releases?per_page=30' % repo, headers={'User-Agent': 'rockchip-tools'})
    with urllib.request.urlopen(req, timeout=30) as r:
        return json.load(r)


def manifest(ask=releases):
    out = []
    for repo in REPOS:
        for r in ask(repo):
            if r.get('draft'):
                continue
            assets = [{'name': a['name'], 'size': a['size'], 'sha256': a['digest'][7:]}
                      for a in r['assets']
                      if (a.get('digest') or '').startswith('sha256:') and not a['name'].startswith('updates.json')]
            out.append({'repo': repo, 'tag': r['tag_name'], 'prerelease': bool(r['prerelease']), 'assets': assets})
    now = datetime.datetime.now(datetime.timezone.utc).strftime('%Y-%m-%dT%H:%M:%SZ')
    return {'schema': 1, 'issued': now, 'releases': out}


def openssl(*args):
    return subprocess.run(('openssl',) + args, check=True, stdout=subprocess.PIPE).stdout


def public_key(key):
    return base64.b64encode(openssl('pkey', '-in', key, '-pubout', '-outform', 'DER')).decode()


def main():
    p = argparse.ArgumentParser()
    p.add_argument('--out')
    p.add_argument('--key')
    p.add_argument('--new-key')
    a = p.parse_args()
    if a.new_key:
        if os.path.exists(a.new_key):
            sys.exit('%s is there already' % a.new_key)
        os.umask(0o077)
        openssl('genpkey', '-algorithm', 'EC', '-pkeyopt', 'ec_paramgen_curve:P-256', '-out', a.new_key)
        print('"%s"' % public_key(a.new_key))
        return
    if not a.out or not a.key:
        p.error('--out and --key, or --new-key')
    file = os.path.join(a.out, 'updates.json')
    with open(file, 'w', newline='\n') as f:
        json.dump(manifest(), f, indent=1)
        f.write('\n')
    with open(file + '.sig', 'w', newline='\n') as f:
        f.write(base64.b64encode(openssl('dgst', '-sha256', '-sign', a.key, file)).decode() + '\n')
    print('%s signed; public key %s' % (file, public_key(a.key)))


if __name__ == '__main__':
    main()
