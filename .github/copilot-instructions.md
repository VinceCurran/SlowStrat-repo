# SlowStrat workspace instructions

## When to use

- Use this guidance for all repo-level assistance in SlowStrat.
- Prefer this file over generic C#/.NET advice for code in `code/`.
- Use it for tasks involving infrastructure in `infra-aws/` or `infra-oci/`.

## What this repo is

- `code/` contains the .NET 9 Slack strategy game application.
- `code/SlackStrategyGame.sln` is the main solution.
- `code/Programs.cs` is the host entrypoint; it wires up the game engine, Slack bot, and event store.
- Game state can run with `InMemoryEventStore` locally or `PostgresEventStore` in production.
- `infra-aws/` and `infra-oci/` contain Terraform for cloud deployment.
- Tests are in `tests/SlowStrat.Tests` (xUnit): `dotnet test tests/SlowStrat.Tests`.

## Build and run

- Build the project:
  ```powershell
  dotnet build code\SlackStrategyGame.sln
  ```
- Run locally:
  ```powershell
  dotnet run --project code\SlackStrategyGame.csproj
  ```
- The app reads configuration from `code/appsettings.json` and environment variables.
- To use Postgres, set `EventStore=Postgres` and configure `ConnectionStrings:GameEvents`.

## Key file locations

- `code/Programs.cs` — host builder and dependency registration.
- `code/SlackStrategyGame.csproj` — project configuration.
- `code/appsettings.json` — local runtime defaults.
- `code/GameLogic/` — core game engine, entities, scheduler, triggers, and persistence.
- `code/SlackBot/` — Slack socket listener, command parsing, and notifications.
- `infra-aws/` — AWS Terraform deployment.
- `infra-oci/` — OCI Terraform deployment.
- `README.md` — authoritative repo overview, architecture summary, and deployment notes.

## Infra and deployment

- Do not change cloud secrets directly in source control.
- If editing Terraform, preserve existing `README.md` guidance and do not duplicate it.
- Keep infrastructure changes isolated to `infra-aws/` or `infra-oci/` as appropriate.

## Documentation and style

- Link to existing docs instead of copying the same architecture or setup text.
- Keep changes focused: the repo is a Slack-driven game, not a generic web app.
- Avoid introducing new conventions unless the user explicitly asks for a refactor.

## Security note

- Slack app tokens and secrets are sensitive.
- Do not suggest committing credentials or tokens to the repository.

## Example prompts

- "Help me add a new command handler in `code/SlackBot/SlackCommandHandler.cs`."
- "Explain how `GameLoopService` fires `MessengerArrivesEvent`."
- "Update `infra-aws/main.tf` to support a second Kubernetes deployment environment."
