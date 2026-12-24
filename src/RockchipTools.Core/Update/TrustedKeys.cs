// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.Update;

public static class TrustedKeys
{
    // Public keys (base64 of SubjectPublicKeyInfo, ECDSA P-256) that may sign
    // updates.json. tools/make_manifest.py writes and signs that file. While
    // the list is empty no signed list is asked for: releases then come from
    // api.github.com only, and firmware is never written.
    public static readonly IReadOnlyList<string> Manifest = [];
}
