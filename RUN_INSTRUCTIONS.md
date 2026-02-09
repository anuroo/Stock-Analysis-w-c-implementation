# Run Instructions (C# / .NET)

## Quick Run
```bash
./run_app.sh
```

## Access
- `http://localhost:8000/signup.html`
- `http://localhost:8000/login.html`
- `http://localhost:8000/dashboard.html`

## Backend APIs
- `POST /api/signup`
- `POST /api/login`
- `GET /api/dashboard` (JWT required)
- `GET /api/stocks` (JWT required)
- `GET /api/sectors` (JWT required)
- `GET /api/metadata`

## Data Storage
- Users DB: `./app.db`
- Sector files: `./Sectors/`
- Nifty 500 files: `./Nifty 500/`
- Metadata file: `./metadata.json`

## Sector Mapping
Add `sector_mapping.csv` / `.xlsx` / `.json` in the repo root to map stocks to sectors.
Columns: `Symbol`, `Sector`, optional `YahooTicker`.
