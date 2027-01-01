"""Run only the existing V2 CLI and score simple reference rules offline. Python 3.10+, .NET 10 Release build."""
from collections import defaultdict
import csv
import json
import math
from pathlib import Path
import statistics
import subprocess
import tempfile

tool = Path(__file__).resolve().parents[2] / 'tools/Pazora.ResearchCatalog'
cli = tool / 'bin/Release/net10.0/Pazora.ResearchCatalog.dll'


def run(*args):
    subprocess.run(['dotnet', cli, *args], check=True, stdout=subprocess.DEVNULL)


def score(records, output, seed, supply):
    groups = defaultdict(list)
    for row in records:
        groups[row['externalProductId'], row['externalVariantId']].append(row)
    errors = defaultdict(list)
    scaled = defaultdict(list)
    total = 0
    for rows in groups.values():
        rows.sort(key=lambda row: row['date'])
        assert len(set(r['date'] for r in rows)) == len(rows) == 180
        for start in range(7, len(rows)-6, 7):
            train = [r['realizedSalesQuantity'] for r in rows[start-7:start]]
            scale = statistics.mean(abs(b-a) for a, b in zip(train, train[1:]))
            for day, row in enumerate(rows[start:start+7]):
                y = row['latentDemandQuantity']
                total += y
                for name, value in [('last', train[-1]), ('weekly', train[day]), ('mean7', statistics.mean(train))]:
                    errors[name].append(value-y)
                    if scale:
                        scaled[name].append(abs(value-y)/scale)
    for name, e in errors.items():
        mae = statistics.mean(map(abs, e))
        wape = 100*sum(map(abs, e))/total
        if name == 'mean7':
            assert abs(wape-output['observedSalesForecastWapeAgainstLatentDemandPercent']) < .01
        values = [mae, math.sqrt(statistics.mean(x*x for x in e)), wape, statistics.mean(e)]
        print(supply, seed, name, len(e), *(round(x, 3) for x in values),
              round(statistics.mean(scaled[name]), 3) if scaled[name] else 'NA', len(scaled[name]))


with tempfile.TemporaryDirectory() as tmp:
    root = Path(tmp)
    run('import', tool/'sample.catalog-import.json', root)
    snapshot, = root.glob('public-catalog-snapshots/*.json')
    print('supply seed rule n MAE RMSE WAPE% bias MASE nScaled')
    for supply in (5, 1):
        config = json.loads((tool/'sample.synthetic-demand-options-v2.json').read_text())
        config['dailyReplenishmentUnits'] = supply
        options = root/'options.json'
        options.write_text(json.dumps(config))
        for seed in (17, 42, 97):
            folder = root/f'{supply}-{seed}'
            run('generate-simulation-v2', snapshot, folder, '2025-01-01', '2025-06-29', str(seed),
                '--confirm-synthetic-only', options)
            data, = folder.glob('synthetic-demand-simulations-v2/*.json')
            run('evaluate-stockout-censoring-v2', data, folder/'score.json')
            out = json.loads((folder/'score.json').read_text())
            assert out['isSynthetic']
            score(json.loads(data.read_text())['records'], out, seed, supply)
            print('censored days / oracle WAPE%', out['censoredProductDays'], out['latentDemandOracleForecastWapePercent'])
            if supply == 5:
                run('replay-simulation-v2', data, tool/'sample.synthetic-replenishment-replay-options.json', folder/'replay.json')
                replay = json.loads((folder/'replay.json').read_text())
                print('replay fill% / lost units / stockout days / holding cost',
                      *(replay[k] for k in ('fillRatePercent','lostSalesUnits','stockoutDays','holdingCost')))
