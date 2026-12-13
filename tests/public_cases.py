"""Run isolated query/DTO pairs from pinned repositories. No external projects are executed."""
from pathlib import Path
import re, subprocess, tempfile, urllib.request, sys, zipfile

def fetch(repo, commit):
    if len(sys.argv) > 1:
        path = Path(sys.argv[1]) / (repo.split('/')[-1] + '.zip')
    else:
        path = Path(tmp) / (repo.split('/')[-1] + '.zip')
        urllib.request.urlretrieve(f'https://codeload.github.com/{repo}/zip/{commit}', path)
    files = zipfile.ZipFile(path)
    assert files.comment.decode() == commit
    return lambda suffix: files.read(next(p for p in files.namelist() if p.endswith(suffix))).decode('utf-8-sig')

def part(source, pattern):
    return re.search(pattern, source, re.S)[0]

def case(name, model, body):
    path = Path(tmp) / (name + '.cs')
    path.write_text('using System; using System.Data; using Dapper; class Sample {\n' +
                    model + '\nobject Run(IDbConnection connection, string userId) {\n' + body + '\n}}')
    return str(path)

with tempfile.TemporaryDirectory() as tmp:
    shop = fetch('microsoft/eShopOnContainers','47943eb3696aea3832d44cf3f6d9ba8d1fe04ad2')
    base = '/Ordering.API/Application/Queries/'
    orders = case('orders', part(shop(base+'OrderViewModel.cs'),r'public record OrderSummary.*?\n    }'),
                  part(shop(base+'OrderQueries.cs'),r'return await connection.QueryAsync<OrderSummary>.*?;').replace('return await','return'))
    dapper = fetch('DapperLib/Dapper','050288cf5c186af282848fbe760322c25de9a9ae')
    handler = dapper('/tests/Dapper.Tests/TypeHandlerTests.cs')
    fooz = case('fooz', part(handler,r'private class Fooz0.*?\n        }'),
                'return '+part(handler,r'connection.Query<Fooz0>\(".*?"\)')+';')
    modular = fetch('kgrzybek/modular-monolith-with-ddd','91c8ef24b4cb6ef558c95d8267fa07d68c7059f8')
    groups = case('groups',part(modular('/GetAllMeetingGroups/MeetingGroupDto.cs'),r'public class MeetingGroupDto.*?\n    }'),
                  part(modular('/GetAllMeetingGroups/GetAllMeetingGroupsQueryHandler.cs'),r'const string sql = .*?;')+
                  '\nreturn connection.QueryAsync<MeetingGroupDto>(sql);')
    subprocess.run(['dotnet','run','--project',str(Path(__file__).parent),'--',orders,fooz,groups],check=True)
