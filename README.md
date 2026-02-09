# Stock Analysis Dashboard (C# / .NET)

This is a .NET implementation of the stock momentum dashboard. It includes:
- JWT authentication + bcrypt hashing
- SQLite user store
- Static HTML/CSS/JS frontend
- Sector/stock APIs that read local precomputed files
- Azure DevOps scheduled pipeline for weekly refresh

## Project Structure
- `backend/` - ASP.NET Core API
- `frontend/` - Static HTML/CSS/JS
- `devops/` - Azure DevOps pipeline schedule
- `update_data.py` - Weekly data refresh script

## Local Run
```bash
./run_app.sh
```
Then open:
- `http://localhost:8000/signup.html`
- `http://localhost:8000/login.html`
- `http://localhost:8000/dashboard.html`

## Data Sources
Place these folders in the repo root for live data loading:
- `Sectors/`
- `Nifty 500/`
- `Nifty 50/` (optional)

Optional sector mapping file to avoid `Unmapped`:
- `sector_mapping.csv` or `sector_mapping.xlsx` or `sector_mapping.json`

## Environment Variables
Set these as App Settings in Azure or in your shell:
- `JWT_SECRET` (required)
- `JWT_EXPIRE_MINUTES` (default 60)
- `DB_PATH` (default `./app.db`)
- `CORS_ORIGINS` (default `http://localhost:8000`)

## Azure App Service (F1)
1. Create App Service (Linux, .NET 8).
2. Set the startup command:
   ```
   dotnet Backend.dll
   ```
3. Set App Settings:
   - `JWT_SECRET`
   - `JWT_EXPIRE_MINUTES`
   - `DB_PATH` = `/home/site/wwwroot/app.db`
   - `CORS_ORIGINS` = `https://<app-name>.azurewebsites.net`
4. Deploy using GitHub Actions or Azure DevOps.

## Azure DevOps Schedule
See `devops/azure-pipelines.yml` for weekly runs of `update_data.py`.
