# Reports and checks tooling

Python 3 (standard library only) tools that read what the headless runner writes, plus the GitHub
Actions workflows that run them. None of this touches game logic: it only reads reports and saves.

| Piece | Run it | What you get |
|---|---|---|
| Automatic checks | `.github/workflows/ci.yml`, on every push to `main` or `claude/**` and on pull requests | Tests, 5-seed observer run to 2150 with sanity checks, 10-year benchmark, and the world report page, with a short summary on the run's page |
| World report page | `scripts/report_page.sh` after `scripts/observe.sh` (or `tools/Reports/report_page.py`) | `reports/world.html`: one self-contained page that works on a phone, with a chart for every yearly figure, one line per seed |
| Balance report | `scripts/balance.sh [SEEDS=20] [UNTIL=2200-01-01]`, or `[soak]` in a commit message (see below) | `reports/balance.md`: share of seeds passing each sanity check (Phase 18 wants 80%+), spread of outcomes at checkpoint years, and whether the world's leaders change |
| Save inspector | `tools/Reports/save_inspect.py info/show/diff/first-split`, or `scripts/divergence.sh [SEED] [UNTIL] [EVERY]` | What a save holds, any part of it by path, every field that differs between two saves, and the first snapshot where two runs that should match split apart |

## Save inspector examples

```
python3 tools/Reports/save_inspect.py info saves/seed1_2030-01-01.sav
python3 tools/Reports/save_inspect.py show saves/seed1_2030-01-01.sav "nations[Brazil].economy"
python3 tools/Reports/save_inspect.py diff a.sav b.sav --limit 20
scripts/divergence.sh 1 2010-01-01 1m     # same seed twice; names the first month that differs
```

Paths take a list entry by id, name or position: `nations[12]`, `nations[Brazil]`, `provinces[0]`.

## Publishing the world report to a web address

The CI run always attaches the page as an artifact (Actions > the run > Artifacts > world-report).
To also get a fixed web address that opens on a phone:

1. Repository Settings > Pages > Build and deployment > Source: **GitHub Actions**.
   This replaces whatever the `gh-pages` branch currently serves.
2. Settings > Secrets and variables > Actions > Variables: add `PUBLISH_REPORT_PAGE` = `true`.

Each CI run on a branch then publishes its page to `https://<owner>.github.io/<repo>/`. The repository
is public, so the page is too.

## Soak and balance runs on GitHub

`.github/workflows/soak.yml` starts three ways:
- `[soak]` in a commit message pushed to `main` or a `claude/**` branch: 20 seeds to 2200.
  `[soak 5]` runs 5 seeds; `[soak 5 2100]` runs 5 seeds to 2100.
- Actions > Soak > Run workflow. GitHub only shows this button once the file is on `main`.
- Nightly, once the file is on `main`. It then checks out the branch named by the repository
  variable `SOAK_BRANCH` (default `main`).

Results: Actions > the Soak run > Artifacts > balance-report (`balance.md`, `balance.html`).

## Why the tools read reports generically

Each game system adds a section with a yearly `series` and a `sanity` block to the observer report.
The tools chart and summarise every numeric field they find, so new phases (war, navy, air,
corporations...) appear without changing these tools. `HEADLINE` in `report_page.py` only sets
which charts come first.
