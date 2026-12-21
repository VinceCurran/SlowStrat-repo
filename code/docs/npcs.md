# Non-player characters

| Who | How they arrive | Pay | What they do when told | What they do on their own |
|---|---|---|---|---|
| **Lord** (*flaith*) | Up to three come with your kingdom, each holding one of its outer tricha cét | none | March, come to court, report, report on someone | Ask for help with trouble, report rivals they see, write to friends, defend a king they still believe in, lead or join a plot |
| **General** | `recruit general [name]`, one per kingdom | none | March, come to court, report, report on someone, stop messengers by force | Patrol, ask for help, go to the aid of a lord who asks, write to friends, lead or join a plot |
| **Fili** (envoy) | `recruit fili [name]`, 15 oz | 1 to 5 oz a game-day | Visit a court: courtly, listen, probe or spy. Report on someone | Visit a neighbouring court, ask to come home if suspected, write to friends, join a plot |
| **Spy** | `recruit spy [name]`, 20 oz | 2 to 5 oz a game-day | Embed at a court or settlement, or root out spies at home. Report on someone | Uncover plots at home, ask to come home if hunted, write to friends, join a plot |
| **Usurper king** | A successful rebel leader takes the throne | | | Answers letters, and helps their own people |
| **Messenger** | One for each message | none | Carries it | Nothing: they have a sheet, but no will of their own |

Each of them has a [character sheet](character-sheet.md), except that a usurper keeps the one they had.

## A day in the life

Once a game-day, whether or not any player is online, each character:

1. **Takes stock.** Has the king written? Is the king ruling at all? Was a plea answered? Favour towards the king goes up or down.
2. **Works out what they could do.** This depends on where they are, their orders, their troubles and their friends.
3. **Chooses.** With an Anthropic API key, Claude picks from that list and writes any letter in the character's own voice. It is asked a game-day ahead, in batches with the other characters. Without one, the choice is a dice roll weighted by personality.

They write to each other by messenger like everyone else, so their letters take time and can be intercepted.

## Asking for help

| Trouble | Who has it | What settles it |
|---|---|---|
| Cattle raiders | lords | a general arriving, or silver |
| A failed harvest | lords | silver |
| A feud between families | lords | a letter from the king |
| A rival's soldiers in the same place | lords, generals | a general arriving, a letter from the king, or the rival leaving |
| Someone is hunting them | filid and spies abroad | new orders, or in the end they flee home |

They write to the king first, and then to a general who might come without being told. An answered plea earns favour. An ignored one costs it.

## How a rebellion happens

1. **Silence.** The king gives no orders and sends no letters. People write to ask why.
2. **Resentment.** After three to eight days without a word, favour starts to fall. Loyal people wait longer. Ambitious people lose patience faster.
3. **A plot.** The most resentful write secretly to the others. Some join, some refuse, and a loyal one may warn the king. The letters can be intercepted, and a spy at home may hear of it.
4. **A demand.** Once enough people have pledged, the leader writes openly: rule, or be replaced.
5. **The rising.** If the king still does nothing, the rebels march on the seat.
6. **The outcome.** Rebels at the seat are set against whoever still stands by the king there. If the rebels win, their leader becomes king and the player loses the kingdom, but can `join` again. If they lose, the leader is outlawed.

A letter, an answered plea or a gift of silver wins people back at any stage up to the fight. A king who keeps ruling is never overthrown for silence alone, though ignoring enough pleas can still do it.
