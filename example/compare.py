"""Rebuild each example separately to isolate compiler diagnostics."""
from pathlib import Path
import subprocess, tempfile, re
root = Path(__file__).resolve().parent
code = (root / 'Example.cs').read_text()
head, body = code.split('public class Example')
cases = re.findall(r'    public object (\w+)(.*?)(?=\n    public object|\n})','public class Example'+body,re.S)
assert len(cases)==7
with tempfile.TemporaryDirectory() as tmp:
    project = Path(tmp)/'Example.csproj'
    project.write_text((root/'Example.csproj').read_text().replace('$(MSBuildThisFileDirectory)../artifacts',str(root.parent/'artifacts')))
    (Path(tmp)/'.editorconfig').write_text('root = true\n[*.cs]\ndotnet_diagnostic.DG003.severity = warning\n')
    for tool in ['Dapper.AOT','DapperGuard']:
        flag = '-p:Compare=' + ('true' if tool=='Dapper.AOT' else 'false')
        subprocess.run(['dotnet','restore',str(project),flag,"--packages",str(Path(tmp)/"packages")],check=True,stdout=subprocess.DEVNULL)
        for name, method in cases:
            (Path(tmp)/'Example.cs').write_text(head+'public class Sample {\n    public object '+name+method+'\n}')
            r=subprocess.run(['dotnet','build',str(project),flag,'--no-restore','-t:Rebuild'],capture_output=True,text=True)
            ids=sorted(set(re.findall(r'(?:warning|error) ([A-Z]+[0-9]+):',r.stdout)))
            if r.returncode and not any(i.startswith('DAP') for i in ids): raise RuntimeError(r.stdout+r.stderr)
            print(tool,name,','.join(ids) or 'clean',flush=True)
