"""Builds the Dalamud custom repository file (repo.json) from the packaged plugin manifest.

usage: make_repo_json.py <BenchExplorer.json> <repo url, e.g. https://github.com/owner/repo>
"""
import json
import sys
import time

manifest = json.load(open(sys.argv[1], encoding="utf-8-sig"))
repo_url = sys.argv[2].rstrip("/")
download = f"{repo_url}/releases/latest/download/latest.zip"

entry = {
    "Author": manifest["Author"],
    "Name": manifest["Name"],
    "InternalName": manifest["InternalName"],
    "AssemblyVersion": manifest["AssemblyVersion"],
    "Description": manifest["Description"],
    "Punchline": manifest.get("Punchline", ""),
    "ApplicableVersion": "any",
    "RepoUrl": repo_url,
    "DalamudApiLevel": manifest["DalamudApiLevel"],
    "DownloadLinkInstall": download,
    "DownloadLinkUpdate": download,
    "DownloadLinkTesting": download,
    "LastUpdate": int(time.time()),
    "AcceptsFeedback": False,
}
print(json.dumps([entry], indent=2))
