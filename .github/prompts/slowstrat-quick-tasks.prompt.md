---
name: slowstrat-quick-tasks
description: "Common SlowStrat repo task prompt for build, run, Slack bot, engine, and infrastructure changes."
---

You are working in the SlowStrat Slack strategy game repository.

Task: <describe the change or question>

Use repository conventions and existing files to answer accurately. If the task is code-related, mention the exact file paths under `code/` or `infra-aws/` / `infra-oci/` as relevant.

Examples:
- "How do I build and run the project locally?"
- "Update the Slack command parser in `code/SlackBot/SlackCommandHandler.cs`."
- "Explain how `GameLoopService` schedules and fires events."
- "Modify `infra-aws/main.tf` to add a second Kubernetes deployment environment."
