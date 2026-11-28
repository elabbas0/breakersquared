#!/usr/bin/env python3
"""Create missing Unity .meta files under Assets/_Project with deterministic GUIDs.

GUID = md5("breaker2:" + relative path), so any machine/agent regenerates identical GUIDs and
scripts never get duplicate or shifting GUIDs. Existing .meta files are never touched.
Usage: python3 tools/gen_meta.py
"""
import hashlib
import os
import sys

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
SCAN = ["Assets/_Project"]

FOLDER = """fileFormatVersion: 2
guid: {guid}
folderAsset: yes
DefaultImporter:
  externalObjects: {{}}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""
SCRIPT = """fileFormatVersion: 2
guid: {guid}
MonoImporter:
  externalObjects: {{}}
  serializedVersion: 2
  defaultReferences: []
  executionOrder: 0
  icon: {{instanceID: 0}}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""
ASMDEF = """fileFormatVersion: 2
guid: {guid}
AssemblyDefinitionImporter:
  externalObjects: {{}}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""
TEXT = """fileFormatVersion: 2
guid: {guid}
TextScriptImporter:
  externalObjects: {{}}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""
TEMPLATES = {".cs": SCRIPT, ".asmdef": ASMDEF, ".asmref": ASMDEF, ".md": TEXT, ".txt": TEXT, ".json": TEXT}


def guid_for(rel):
    return hashlib.md5(("breaker2:" + rel.replace("\\", "/")).encode()).hexdigest()


def write_meta(path, template):
    meta = path + ".meta"
    if os.path.exists(meta):
        return False
    rel = os.path.relpath(path, ROOT)
    with open(meta, "w", newline="\n") as f:
        f.write(template.format(guid=guid_for(rel)))
    print("created", os.path.relpath(meta, ROOT))
    return True


def main():
    created = 0
    for scan in SCAN:
        base = os.path.join(ROOT, scan)
        # The scan root itself (e.g. Assets/_Project) needs a folder meta too.
        created += write_meta(base, FOLDER)
        for dirpath, dirnames, filenames in os.walk(base):
            dirnames[:] = [d for d in dirnames if not d.startswith(".")]
            for d in dirnames:
                created += write_meta(os.path.join(dirpath, d), FOLDER)
            for fn in filenames:
                if fn.endswith(".meta") or fn.startswith("."):
                    continue
                ext = os.path.splitext(fn)[1].lower()
                tpl = TEMPLATES.get(ext)
                if tpl is None:
                    print("skip (no template, let Unity create it):", os.path.join(dirpath, fn), file=sys.stderr)
                    continue
                created += write_meta(os.path.join(dirpath, fn), tpl)
    print(f"{created} meta file(s) created")


if __name__ == "__main__":
    main()
