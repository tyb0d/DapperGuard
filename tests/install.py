"""Exercise the packed analyzer in a clean consumer, including an error-free rebuild."""
import os
from pathlib import Path
import re
import subprocess
import tempfile
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[1]
version = ET.parse(root / "src/DapperGuard.csproj").findtext(".//Version")
source = root / "artifacts"
if not (source / f"Tyb0d.DapperGuard.{version}.nupkg").is_file():
    raise SystemExit("Run dotnet pack src -o artifacts first")

with tempfile.TemporaryDirectory() as tmp:
    folder = Path(tmp)
    env = dict(os.environ, NUGET_PACKAGES=str(folder / "packages"))
    def run(*args):
        result = subprocess.run(["dotnet", *args], cwd=folder, env=env, text=True,
                                stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        if result.returncode:
            raise RuntimeError(result.stdout)
        return result.stdout

    run("new", "classlib", "--name", "Consumer", "--output", ".", "--framework", "net8.0", "--no-restore")
    run("add", "package", "Dapper", "--version", "2.1.66")
    run("add", "package", "Tyb0d.DapperGuard", "--version", version, "--source", str(source))
    (folder / ".editorconfig").write_text("root = true\n[*.cs]\ndotnet_diagnostic.DG003.severity = warning\n")
    sample = (root / "example/Example.cs").read_text()
    code = folder / "Class1.cs"
    code.write_text(sample)
    output = run("build", "--no-restore", "-t:Rebuild")
    ids = set(re.findall(r"warning (\w+):", output))
    if ids != {"DG001", "DG002", "DG003", "DG004"}:
        raise RuntimeError(output)
    print("PASS new consumer reported all four rules", flush=True)
    sample = (sample.replace("FristName", "FirstName").replace("new { Id = 1 }", "new { UserId = 1 }")
              .replace('= @UserId");', '= @UserId", new { UserId = 1 });')
              .replace(", Extra = 2", "").replace("t.Id AS UserId", "t.Id AS TeamId")
              .replace("public int UserId", "public int TeamId { get; set; }\n    public int UserId"))
    code.write_text(sample)
    run("build", "--no-restore", "-t:Rebuild", "-warnaserror")
    if any((folder / "bin").rglob("DapperGuard.dll")) or any((folder / "bin").rglob("*ScriptDom.dll")):
        raise RuntimeError("Analyzer assemblies leaked into runtime output")
    print("PASS corrected consumer built cleanly without analyzer DLLs in output")
