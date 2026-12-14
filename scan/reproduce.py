"""Download the pinned source archives into a cache and run the static survey."""
import csv
import os
from pathlib import Path
import subprocess
import sys
import urllib.request
import zipfile

root = Path(__file__).resolve().parent
cache = Path(sys.argv[1] if len(sys.argv)>1 else root / 'archives').resolve()
cache.mkdir(parents=True, exist_ok=True)
files = []
with (root / os.environ.get('SURVEY_MANIFEST', 'sources.csv')).open() as f:
    for row in csv.DictReader(f):
        repo, commit = row['repo'], row['commit']
        archive = cache / (repo.replace('/', '__') + '.zip')
        if not archive.exists():
            print('Downloading', repo, file=sys.stderr)
            urllib.request.urlretrieve(f'https://codeload.github.com/{repo}/zip/{commit}', archive)
        with zipfile.ZipFile(archive) as z:
            if z.comment.decode() != commit:
                raise ValueError(f'Wrong commit for {repo}')
        files.append(str(archive))
subprocess.run(['dotnet', 'build', str(root), '-c', 'Release'], stdout=sys.stderr, check=True)
subprocess.run(['dotnet', str(root / 'bin/Release/net8.0/Scan.dll'), *files],
               env=dict(os.environ, DOTNET_PROCESSOR_COUNT='4'), check=True)
