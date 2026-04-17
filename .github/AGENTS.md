# SlowStrat Custom Agents

This repository currently uses the default Copilot chat agent behavior with workspace-level guidance in `.github/copilot-instructions.md`.

## Purpose

Use this file to document custom agents or recommended agent workflows for SlowStrat.

## Recommended usage

- `Help me add a new command handler in code/SlackBot/SlackCommandHandler.cs.`
- `Explain the event sourcing flow in code/GameLogic/`.
- `Update infra-aws/main.tf to support a second Kubernetes deployment environment.`
- `Find where Slack tokens are loaded and how the bot is configured.`

## Notes

- No custom agent implementations are defined yet.
- For repo-specific tasks, use the workspace instructions in `.github/copilot-instructions.md`.
- If you want, this file can later be expanded with named agent tasks for `infra`, `game logic`, or `slack` work.
