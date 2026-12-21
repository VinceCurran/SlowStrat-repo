# SlowStrat

A multiplayer real-time strategy game played through Slack. Inspired by pre-modern command and control — orders travel across the map carried by physical messengers, armies march in real time, and you never have instant knowledge of the battlefield.

## Concept

You play as a king or queen issuing orders to generals. The core mechanic is **realistic delay**:

- Orders are carried by messengers who physically travel the map
- A messenger can be intercepted, killed, or delayed
- Armies march at realistic speeds
- Acknowledgements travel back the same way

**Example:** Your general is 2 game-days away and you order him to march to a city 3 game-days from his position.

| Event | When |
|---|---|
| You send the order | Day 0 |
| Messenger reaches the general | Day 2 |
| General begins marching | Day 2 |
| Army arrives at the city | Day 5 |
| You receive "general is marching" message | Day 4 (2 days back) |

Time runs in real time with a configurable multiplier (e.g. `1440` = 1 game-day per real minute).

---

## How to play

Each player plays in a **private direct message with the bot**. Nobody else can see your orders, your generals or the letters you receive. The bot ignores commands typed in shared channels (it tells you privately to DM it instead), and the only way players can talk to each other in the game is by sending messengers, who take game-days to ride across the map.

```
join Aodh                                   claim a free kingdom and become King Aodh
recruit general Conall                      raise a general at your seat
order General Conall to move to Uí Maine    send your general an order by messenger
order General Conall to report              have a general write back with where they are and who they see
order General Conall to report on Lord Cathal   ask what they make of someone (they may be wrong, or lying)
order Lord Cathal to come to court          bring one of your people to your seat
judge Lord Cathal                           take the measure of someone who is at your seat
send Lord Cathal: I rule in your favour     write to one of your own people
grant 5 to Lord Cathal                      send silver by messenger
show court                                  everyone who serves you, and when you last exchanged letters
order General Conall to intercept messengers at Uí Maine   stop messengers by force, an act of aggression
show map                                    who holds what, and where your people were last reported
show enemies                                rival units your people have seen, where and how long ago
show tc Ui Maine Thoir                      one place and every road out of it, with travel days
show route to Clann Cholmain                fastest way there from your seat, leg by leg
recruit fili Dallán                         hire a poet as your envoy (15 oz of silver)
recruit spy Dub                             hire a spy (20 oz of silver)
order Fili Dallán to go to King Niall and listen   send them to a rival's seat, and say how bold to be
order Spy Dub to embed in Uí Maine           have a spy live in a settlement and intercept messengers
show agents                                 your filid and spies, their orders and their pay
show agent Dallán                           one agent's background, orders and letters
show silver                                 treasury, income and wages
expel Fili Corc                             send a rival's fili away from your seat
dismiss Dub                                 let an agent go, once they are home
show rulers                                 who else is playing, and where their seat is
send King Niall: Shall we march together?   send a letter to another ruler by messenger
help                                        every command
```

Place names ignore accents and case, and can be shortened as long as only one place fits. A tuath's name means its central tricha cét (Lár). A march order is checked when you give it, so a misspelt place is caught straight away.

The map itself lives in [`code/Maps/ireland.json`](code/Maps/ireland.json); see [`code/Maps/README.md`](code/Maps/README.md) to change it or make another.

`join` gives you an unruled tuath, preferring a province where nobody else has their seat. You can only order your own generals. A letter is delivered to the other ruler's DM when the messenger arrives, with a hint for how to reply.

### What you know, and when

You never see where units really are, not even your own. Everything the bot shows you is the last word that reached your seat, with its age in game-days.

- Marches go one tricha cét at a time, so units can meet on the road.
- A general writes home when they get an order to march, finish a march, or are told to `report`, and whenever they meet a rival. They also report rivals who arrive at or leave the place they're in. Each report lists everyone they can see and travels by messenger, so it's already old when you read it.
- Rivals see you too, and write home to their own ruler.
- Rulers see for themselves, at once, whoever comes to their own seat.
- Orders ride to where a general last reported from. If they have moved on, the messenger follows, which takes longer than the estimate you were given.
- Who rules which land, and where each ruler has their seat, is public.

### Envoys, spies and silver

Two kinds of agent gather intelligence at a rival's seat. Orders and reports travel by messenger like everything else.

- A **fili** (plural *filid*) is a poet, received openly at any court. If caught prying they are sent home, and that ruler never receives them again.
- A **spy** lives unseen among the people of a ruler's seat, or of the chief settlement of any tuath. They can't work in open country. If caught they are killed, and may give up your name first. You only hear once the news has travelled home.
- A spy **at home** is your counter-intelligence, rooting out enemy agents at your seat.

How bold they are is part of the order. Each step at a court also turns up everything in the steps above it.

| Order | What they can learn | Fili's pay | Spy's pay |
|---|---|---|---|
| at home | nothing; a spy roots out enemy agents | 1 oz | 2 oz |
| `courtly` | how rich the court looks, which other filid are there | 2 oz, no risk | |
| `listen` | where that ruler's own generals and armies last reported from, and where they are bound | 2 oz | 3 oz |
| `probe` | the size of the treasury, and which rival units that ruler knows about | 3 oz | 4 oz |
| `spy` | letters that ruler sent or received in the last 5 game-days, where their agents are, and whatever messengers carry through | 5 oz | 5 oz |
| `embed in [settlement]` | whatever messengers carry through, and which rival units come and go | | 4 oz |

Pay is per game-day. You start with 40 oz of silver and get 1 oz a game-day for each tricha cét you hold. Agents stop work when you run out. An agent only learns what the court knows, so their news can be old or incomplete.

**Character sheets.** Lords, generals, filid, spies and messengers all have a written background, a personality and six attributes from 1 to 10. You are told the background. The rest you have to judge for yourself, and you can be wrong (see *Your people* below).

| Attribute | What it does |
|---|---|
| Charisma | Gets a fili's hosts talking. Helps any agent pass unsuspected, and a spy hunter find informers. |
| Intelligence | Learns more at court and gets at more messages. Matters most for rooting out spies. A sharp general at your seat helps too, and a sharp messenger is likelier to notice someone at their satchel. |
| Guile | Learns secrets, gets at messages and avoids being caught. |
| Loyalty | Keeps a captured spy from naming you. Makes anyone slower to resent a ruler who neglects them. |
| Ambition | How fast neglect turns to resentment, and how readily they join a plot. |
| Initiative | How soon they act without being told. |

Agents also learn more in the province that fostered them.

**Rooting out spies.** Each game-day your hunters' attributes are set against those of each enemy agent at your seat. A near miss brings you a warning, and makes that agent easier to catch from then on.

**Intercepted messages.** Messengers ride through each place on their way, carrying letters, orders or reports. A rival's spy embedded in one of those places may copy what they carry and send it to their ruler, along with any sightings it held. The original still arrives. Sometimes the messenger notices, and the ruler who receives the message is warned. The copy travels by messenger as well, so another ruler's spy can intercept that in turn. Words spoken at the same place, such as orders to someone at your seat, can't be intercepted.

**Stopping messengers by force.** A general can hold a place on the road and seize messages there: `order General Conall to intercept messengers at Uí Maine`. That stops every rival's messengers. Add `from King Niall` to stop only King Niall's, and use `let messengers pass` or a new march order to end it.

- The message is taken and never arrives. Your general sends its contents home to you.
- It is an open act of aggression. The messenger is let go and rides home to tell their ruler which of your units did it, which that ruler may take as an act of war. The ruler who was meant to get the message isn't told.
- The odds set the general's Intelligence and Guile against the messenger's Intelligence. A messenger who gets away delivers the message with a warning of who chased them.

The game doesn't track war and peace, so what happens next is up to the players.

### Your people have minds of their own

Your kingdom comes with up to three **lords**, each holding one of its outer tricha cét. Lords, generals, filid and spies each keep a record of everything that happens to them, and decide once a game-day what to do, whether or not you are there. They write to each other, make friends, go on errands and ask for help. [`code/docs`](code/docs) has a [sample character sheet](code/docs/character-sheet.md), [who does what](code/docs/npcs.md) and [every kind of unit](code/docs/units.md).

- **They ask for help**, from you and from each other: raiders, a failed harvest, a feud, a rival's soldiers, or a spy hunter closing in. Send a general, silver (`grant`) or a letter (`send`), depending on what they need. An ignored plea is remembered.
- **They judge you by your silence.** After three to eight game-days without a word, goodwill starts to fall. In time the resentful look for allies, then demand that you rule, then march on your seat. In test runs a king who did nothing at all fell after 22 to 44 game-days, and one who wrote to somebody every four days never did.
- **You can win them back** with letters, silver and answered pleas, right up to the fight. If you lose, the rebels' leader takes the throne, and you can `join` again under a new name.
- **You never see their true character.** `judge` anyone at your seat, or ask one character about another. Guile hides disloyalty and ambition, Intelligence sees through it, and friends and fellow plotters shade the truth.
- Time when the bot isn't running doesn't count against you.

**Claude plays the characters (optional).** With `ANTHROPIC_API_KEY` set, Claude picks what each character does from what the rules allow that day, and writes their letters. It gets that character's sheet, situation and recent record, and nothing they wouldn't know. When the answer isn't needed for at least an hour, questions about every character are collected for five minutes and sent as one [batch](https://platform.claude.com/docs/en/build-with-claude/batch-processing), at half the price. At normal speed that covers all of it. On a fast clock, or if a batch is late, they are asked one at a time. `NpcThoughtsPerHour` (default 60) caps those single requests, and past it the dice decide.

**Claude reads agents' orders (optional).** With the same key, and in the same batches, Claude reads the background and your exact orders once a game-day for each agent at a court. It moves the odds up or down a little and writes the opening line of their reports. The game still decides what they learn, and Claude is never told any secrets. `AgentModel` picks the model (default `claude-opus-5-6`). Orders and character sheets go to Anthropic. The game works without a key.

**Plain English (optional).** With the same key you can write to the bot in your own words: *tell Conall to head for Uí Maine, and give Cathal 5 silver*. Exact commands run as they always have. Claude turns anything else into those same commands, asking at once because you are waiting. The reply shows the commands it chose. It asks when something is missing or unclear, and it waits for your *yes* before dismissing or expelling anyone or stopping messengers by force. Claude is told your message, who serves you and where they last reported, who rules where, and nothing you couldn't look up yourself. Each player gets 60 such messages an hour.

### Slack app settings this needs

In the Slack app config (api.slack.com/apps):

- **App Home → Show Tabs → Messages Tab**: on, and tick *Allow users to send Slash commands and messages from the messages tab*.
- **OAuth & Permissions → Bot Token Scopes**: `chat:write` and `im:history`. Remove `channels:history` / `groups:history` if you added them; the bot doesn't need to read channels.
- **Event Subscriptions → Subscribe to bot events**: `message.im`.

Reinstall the app to the workspace after changing scopes.

---

## Architecture

```
Slack message
    │
    ▼
SlackBotService          (Socket Mode listener)
    │
    ▼
SlackCommandHandler      (parses /order command)
    │
    ▼
GameEngine.DispatchOrder (spawns a Messenger entity on the map)
    │
    ▼
EventScheduler           (priority queue of future events)
    │
    ▼
GameLoopService          (ticks every second, fires due events)
    │
    ├── MessengerArrivesEvent → recipient's Triggers fire
    │       └── MoveOrderTrigger → schedules army march + spawns ack messenger
    │
    └── EntityArrivesEvent → entity location updated, next leg scheduled, reports sent by messenger
```

### Core model

**Entities** — everything on the map inherits from `Entity`:

| Class | Description |
|---|---|
| `King` | The player. Has a `SlackUserId` for DM notifications. Can move. |
| `General` | Commands armies. Has `MoveOrderTrigger` by default. |
| `Army` | A military unit with a `Size`. |
| `Messenger` | Carries a `Message` to a recipient. Can be killed — which cancels delivery. |

**Events** — scheduled in the `EventScheduler` priority queue, fired by `GameLoopService`:

| Event | Meaning |
|---|---|
| `MessengerArrivesEvent` | A messenger reaches their recipient and delivers the message. |
| `EntityArrivesEvent` | A general or army completes one leg of a march and arrives at a region. |

**Triggers** — each entity holds a list of `ITrigger`. When an event fires for an entity, all matching triggers run and may schedule new events or spawn new messengers.

| Trigger | Fires when | Does |
|---|---|---|
| `MoveOrderTrigger` | General receives a "move to X" message | Starts or redirects the march + sends a report to the king |
| `ReportOrderTrigger` | General receives a "report" message | Sends a report to the king |

**Intelligence** — `GameState.Intel` holds what each ruler knows: the latest `Sighting` of each unit. A `Message` can carry a `Report` (a list of sightings), which is added to the king's knowledge when the messenger arrives. Anything shown to a player must be read from `Intel`, never from `Entities`.

**Map** — a graph of `Region` nodes with weighted edges (travel time in game-days). `Map.ShortestTravelTime` uses Dijkstra to find the fastest route between any two regions.

### Event store

Game state is persisted via an **event sourcing** pattern. Two implementations share a common `IEventStore` interface:

| Implementation | When to use |
|---|---|
| `InMemoryEventStore` | Local development — no database, state resets on restart |
| `PostgresEventStore` | Production / cluster — full durability, survives restarts |

Controlled by `appsettings.json`:

```json
{ "EventStore": "InMemory" }
```

Or via environment variable in Kubernetes:
```yaml
- name: EventStore
  value: "Postgres"
- name: ConnectionStrings__GameEvents
  valueFrom:
    secretKeyRef:
      name: postgres-credentials
      key: connection-string
```

**What is stored:**

| Table | Contents |
|---|---|
| `fired_events` | Append-only log of everything that has happened — used to rebuild state on restart |
| `pending_events` | Events scheduled but not yet fired — restored to the scheduler on restart |

**Fired event types logged:**

| EventType | When | Rebuilds |
|---|---|---|
| `EntityRegistered` | Entity added to the game (king, general, messenger, fili, spy) | Re-creates entity in registry |
| `MessengerArrived` | Messenger delivered their message | Updates messenger's location |
| `EntityArrived` | General/army completed a leg of a march | Updates entity's location |
| `MessageCopied` | A spy read a messenger's message on the road | Marks who has copied it and whether the messenger noticed |
| `AgentChanged` | A fili or spy got orders, was caught, or learned something | Replaces that agent's state |
| `AgentGone` | An agent was dismissed, or word of their death got home | Removes the agent |
| `SilverSettled` | Silver was spent, or wages changed | Sets a kingdom's balance at that moment |
| `IntelGained` | A report reached a king, or they saw something themselves | Updates what that king knows |
| `MessengerKilled` | Messenger intercepted | Marks messenger as dead |
| `NpcChanged` | A character's day passed, or something changed their mind | Replaces that character's state of mind |
| `NpcRemembers` | Something happened to a character | Adds a line to their record |
| `KingActed` | A ruler gave an order, wrote or paid | When their people last heard of them |
| `KingOverthrown` | A rebellion succeeded | Puts the rebels' leader on the throne |
| `NpcGone` | A failed rebel leader fled | Removes them |

**Startup replay sequence:**
1. Load all `fired_events` in order → replay each to rebuild entity positions
2. Load all `pending_events` → deserialize and restore to `EventScheduler`
3. If no events exist → seed fresh game state

### Time

`GameClock` converts game-days to real time using a multiplier:

```json
// appsettings.json
{
  "TimeMultiplier": 1.0
}
```

| Multiplier | 1 game-day = |
|---|---|
| `1.0` | 1 real day (production) |
| `1440` | 1 real minute (development) |
| `86400` | 1 real second (testing) |

---

## Game loop

The game runs as a single .NET process with two concurrent background services:

```
┌─────────────────────────────────────────────────────────────┐
│  GameLoopService  (ticks every real second)                 │
│                                                             │
│  loop:                                                      │
│    events = EventScheduler.GetDueEvents(now)                │
│    for each event:                                          │
│      if MessengerArrivesEvent:                              │
│        check messenger.IsAlive (could have been killed)     │
│        move messenger to recipient's location               │
│        call recipient.HandleEvent()  → triggers fire        │
│        if recipient is King → Slack DM the player           │
│                                                             │
│      if EntityArrivesEvent:                                 │
│        update entity.Location to destination                │
│        call entity.HandleEvent()  → triggers fire           │
│        send reports home by messenger                       │
└─────────────────────────────────────────────────────────────┘

┌─────────────────────────────────────────────────────────────┐
│  SlackBotService  (Socket Mode, always connected)           │
│                                                             │
│  on message starting with "/order":                         │
│    parse recipientId + content                              │
│    GameEngine.DispatchOrder(slackUserId, recipientId, msg)  │
│      → create Message                                       │
│      → create Messenger entity at King's location           │
│      → schedule MessengerArrivesEvent at:                   │
│           now + ShortestTravelTime(king, recipient)         │
└─────────────────────────────────────────────────────────────┘
```

### Trigger execution

When an event fires for an entity, each trigger on that entity is checked in order:

```
entity.HandleEvent(event, state)
  for each trigger in entity.Triggers:
    if trigger.CanHandle(event):
      trigger.Handle(event, state)
        → may schedule new events via state.Scheduler
        → may register new Messenger entities via state.Entities
        → may read/update entity positions via state.Map
```

Triggers are composable — a general could have multiple triggers (respond to move orders, respond to attack orders, etc.) and each fires independently.

### Scheduling

All timing goes through `GameClock.After(gameDays)` which applies the time multiplier:

```
realFireTime = DateTime.UtcNow + TimeSpan.FromDays(gameDays / multiplier)
```

Events are stored in a `PriorityQueue<GameEvent, DateTime>` keyed by fire time. The game loop dequeues everything with `ScheduledTime <= now` on each tick.

---

## Data structures

### Entity

```
Entity (abstract)
├── Id          string       unique identifier (e.g. "GeneralL")
├── Type        EntityType   King | General | Army | Messenger
├── FactionId   string       which kingdom this entity belongs to
├── Location    Region       current position on the map
└── Triggers    List<ITrigger>
```

### Message

```
Message
├── Id          string (GUID)
├── SenderId    string        entity ID of the sender
├── RecipientId string        entity ID of the intended recipient
├── Content     string        e.g. "move to Prague"
└── SentAt      DateTime
```

A `Messenger` is an `Entity` that wraps a `Message` and travels to the recipient. If killed (`messenger.Kill()`), the `MessengerArrivesEvent` is ignored when it fires — the message is lost.

### Map

```
Map
└── regions: Dictionary<string, Region>
    └── Region
        ├── Name       string
        └── Neighbors  Dictionary<Region, double>   (travel time in game-days)
```

Travel time between non-adjacent regions is resolved with Dijkstra's algorithm (`Map.ShortestTravelTime`). Edge weights are one-way — different travel times in each direction can be set (e.g. crossing a mountain pass is slower going up).

### EventScheduler

```
PriorityQueue<GameEvent, DateTime>
```

All future state changes are expressed as events with a scheduled fire time. Nothing mutates game state directly — everything goes through the scheduler. This means the full future of the game is inspectable at any time (useful for debugging or displaying "pending events" to players).

### GameState

Single container passed to all triggers and the game engine:

```
GameState
├── Map          Map
├── Entities     EntityRegistry   (Dictionary<string, Entity> + typed queries)
├── Scheduler    EventScheduler
└── Clock        GameClock
```

Triggers receive `GameState` directly, giving them full access to spawn messengers, schedule events, and query the map — without coupling to `GameEngine`.

---

## Project structure

```
code/
  Programs.cs                  Entry point, DI wiring
  GameLogic/
    Entity.cs                  Abstract base for all map entities
    King.cs / General.cs / Army.cs / Messenger.cs
    Message.cs                 Content carried by a Messenger
    Intelligence.cs            What each ruler knows (sightings)
    FieldReport.cs             What units see and how they write home
    Courier.cs                 Sends messengers
    March.cs                   Leg-by-leg marches
    ITrigger.cs                Trigger interface
    MoveOrderTrigger.cs        General responds to move orders
    GameEvent.cs               Event types (MessengerArrives, EntityArrives)
    EventScheduler.cs          Priority queue of future events
    GameEngine.cs              Dispatches orders, processes events
    GameLoopService.cs         Background service, ticks the scheduler
    GameState.cs               Container: Map + Entities + Scheduler + Clock
    EntityRegistry.cs          Typed entity lookup
    GameClock.cs               Real-time to game-time conversion
    Map.cs / Region.cs         Graph map with Dijkstra pathfinding
    MapLoader.cs               Hardcoded starting map (Berlin ↔ Prague, 3 days)
    IGameNotifier.cs           Notification interface
    IEventStore.cs             Event store interface
    InMemoryEventStore.cs      In-memory implementation (local/testing)
    PostgresEventStore.cs      Postgres implementation (production)
    GameEventsDbContext.cs     EF Core DbContext for Postgres
    GameEventSerializer.cs     JSON serialization for scheduler events
    PersistedEvent.cs          Fired event record (append-only log)
    PendingEvent.cs            Scheduled event record (restored on restart)
  SlackBot/
    SlackBotService.cs         Socket Mode listener
    SlackCommandHandler.cs     Parses /order commands
    SlackNotifier.cs           Sends Slack DMs to players

infra/
  main.tf                      OCI infrastructure (VCN, VM, Vault, IAM)
  variables.tf                 Input variables
  outputs.tf                   VM public IP
  user_data.sh                 Cloud-init: installs k3s, deploys the bot
  terraform.tfvars.example     Template — copy to terraform.tfvars and fill in

deploy/
  chart/
    deployment.yaml            Kubernetes deployment (app + event store config)
    postgres.yaml              Postgres StatefulSet + headless Service
    secret.yaml                Secret template (values injected by Terraform)
```

---

## Infrastructure

Three deployment options are provided: two cloud setups using k3s with Postgres, and a local Linux daemon:

### OCI Free Tier (infra-oci/)

**Hardware**: ARM VM (`VM.Standard.A1.Flex`, 2 OCPU / 12GB RAM) — **Always Free tier**

**Secrets**: OCI Vault with instance principal auth (no credentials on VM)

```bash
cd infra-oci
cp terraform.tfvars.example terraform.tfvars
# fill in terraform.tfvars with OCI credentials

terraform init
terraform apply
```

See [infra-oci/README.md](infra-oci/README.md) for detailed OCI setup.

### AWS Free Tier (infra-aws/)

**Hardware**: t3.micro EC2 instance (1 vCPU, 1GB RAM) — **750 hours/month free**

**Secrets**: AWS Secrets Manager with IAM instance profile

```bash
cd infra-aws
cp terraform.tfvars.example terraform.tfvars
# fill in terraform.tfvars with AWS credentials and key pair

terraform init
terraform apply
```

See [infra-aws/README.md](infra-aws/README.md) for detailed AWS setup and cost estimates.

### Local Linux daemon (deploy-linux/)

Runs the bot as a systemd service on any Linux host, with Postgres in a local Docker container. No cloud account needed.

```bash
sudo ./deploy-linux/install.sh
```

See [deploy-linux/README.md](deploy-linux/README.md).

### Deploy Comparison

| Feature | OCI | AWS |
|---------|-----|-----|
| Instance Type | ARM A1.Flex (2 OCPU, 12GB) | t3.micro (1 vCPU, 1GB) |
| Free Tier | Always free | 750 hours/month |
| Secrets Management | OCI Vault | AWS Secrets Manager (~$0.40/mo) |
| Time to Provision | Often capacity constrained | Reliable, minutes |
| Regional Availability | Limited | Wide |
| Complexity | Higher (IAM, tags, dynamic groups) | Lower (simpler IAM) |

Both setups are identical once running — same k3s cluster, same Postgres, same bot deployment.

### Required Slack configuration

In the [Slack API dashboard](https://api.slack.com/apps):

1. Enable **Socket Mode** → generates `SLACK_APP_TOKEN` (`xapp-...`)
2. Add bot scopes: `chat:write`, `im:write`
3. Subscribe to events: `message.im`, `message.channels`
4. Install to workspace → generates `SLACK_BOT_TOKEN` (`xoxb-...`)
