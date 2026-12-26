# ReUse@UiTM

ReUse@UiTM is a campus sharing platform for borrowing, donating, and exchanging academic items. It was built as a UiTM CSC577 group software engineering project supporting SDG 12, Responsible Consumption and Production.

[Open the staging demo](https://reuse-uitm.up.railway.app/items)

## What it does

- Students can publish photo listings, request items, agree on collection, confirm handover or return, and leave feedback.
- Administrators can review reports, suspend or restore student accounts, and inspect moderation history.
- The sustainability dashboard summarizes reuse activity and estimated savings.
- Gemini embeddings support similarity search. Keyword search stays available when suggestions cannot be returned.

## Stack

ASP.NET Core 10 MVC with Razor views, Entity Framework Core, MySQL, and the Gemini API. The staging demo uses Docker and Railway. The React, TypeScript, and Tailwind prototype remains in `frontend/` alongside acceptance scripts and the labelled search fixture.

## Run locally

Install the .NET 10 SDK. From the repository directory, run the Razor app in Development mode with the seeded in-memory database:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project backend/ReUseUiTM.Api --no-launch-profile --urls http://localhost:5050
```

Open [localhost:5050/items](http://localhost:5050/items). To use MySQL, set `Database__UseInMemory=false` and supply the connection string through `ConnectionStrings__MySql`. The app applies migrations at startup. For Gemini, supply `Gemini__ApiKey` as a server-side environment variable or the `Gemini:ApiKey` development user secret.

For a container setup, copy `.env.example` to `.env`, fill in the two MySQL password variables, and run `docker compose up --build`.

## Staging deployment

Railway builds the Razor service from the GitHub `main` branch when a new commit is pushed. Test changes on a feature branch before merging them into `main`. Staging configuration and persistent MySQL data are managed in Railway.

## Verification

```sh
dotnet test backend/ReUseUiTM.Tests
```

The [SDD checklist](SDD-CHECKLIST.md) records workflow, search, access control, backup, and staging checks. The [30 labelled search queries](frontend/fixtures/ts10-reference.json) and [per-query results](frontend/fixtures/ts10-results.json) document the Gemini relevance evaluation.
