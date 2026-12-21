# Character sheets

Every general, lord, fili and spy has a character sheet. It has two jobs: the attributes drive the rules, and the written parts tell the AI who this person is. The king never sees the true sheet, only [what people make of them](#what-the-king-sees).

The sheet has four parts:

| Part | Changes during play? | Who sees it |
|---|---|---|
| Background | no | their ruler, the AI |
| Personality | no | the AI. Their ruler sees a judgment, which can be wrong |
| Attributes, 1 to 10 | no | the rules and the AI. Their ruler sees a judgment, which can be wrong |
| Record and state of mind | yes, all the time | the rules and the AI. Their ruler sees only the letters between the two of them |

## Sample

### Lord Cathal of Uí Maine

**Holds:** Uí Maine Thiar, for King Aodh

**Background.** Won back the family's land in a lawsuit that lasted eleven years. Was fostered in Mumhan and still has friends there. Never forgets a face.

**Personality.** Proud. Counts every slight, and expects to be asked before things are decided.

| Attribute | Score | What it does |
|---|---|---|
| Charisma | 6 | Wins people over, to a ruler or to a plot |
| Guile | 4 | Lies, and spots liars |
| Intelligence | 8 | Notices what matters |
| Loyalty | 3 | How long they forgive a ruler who neglects them |
| Ambition | 8 | How fast neglect turns into resentment, and how readily they join a plot |
| Initiative | 6 | How soon they act without being told |

**State of mind** (hidden from the king)

| | |
|---|---|
| Favour towards King Aodh | 22 of 100 |
| Days since the king last wrote | 9 |
| Trouble | cattle raiders, 6 days, asked for help, no answer |
| Friends | General Conall +4, Lord Fergal +1 |
| Plot | leads one; Lord Fergal has pledged |

**Record**

> - Day 0. I hold Uí Maine Thiar for King Aodh.
> - Day 5. Raiders are driving off my cattle.
> - Day 5. I wrote to King Aodh: "Raiders are driving off cattle at Uí Maine Thiar. Send General Conall, or silver to hire spears."
> - Day 7. I wrote to General Conall, asking the same.
> - Day 9. General Conall came to my aid and the raiders fled.
> - Day 10. The king never answered my plea.
> - Day 14. I wrote to Lord Fergal: "The seat may as well be empty..."
> - Day 16. Lord Fergal wrote to me: "I am with you."

The record holds every letter sent or received, every order, every journey, everyone they meet, and every plea answered or ignored. It is saved with the game. When the AI decides what a character does next, or what they write, it reads the sheet and the latest part of the record. It is never told anything the character wouldn't know.

## What the king sees

The king knows someone's background, and the letters between the two of them. For the rest there are two ways to find out:

- **`judge Lord Cathal`**, while Cathal is at the king's seat. Bring them there with `order Lord Cathal to come to court`.
- **`order General Conall to report on Lord Cathal`**, which asks someone else what they think. The answer comes by messenger.

Either way the answer is in words, not numbers, and it can be wrong:

> Charisma middling, Guile very low, Intelligence high, Loyalty high, Ambition middling, Initiative middling.
> Warm-hearted. Writes to friends often, and forgives easily. They seem content with their king.

| What matters | Effect |
|---|---|
| The subject's Guile | Hides disloyalty, ambition, resentment and Guile itself, and can show a false personality |
| The judge's Intelligence | Sees through that. The king counts as 5 |
| Friendship between them | Friends are kind and rivals are harsh. A close friend may warn the subject that the king is asking |
| Being in the same plot | They cover for each other |
| Never having met | A wilder guess, and they say so |

The same judge always gives the same view of someone's nature, so asking twice doesn't help. Asking someone else does.

## How a sheet is made

An origin (one of five for each kind of person), a quirk and a temperament are rolled, and each shifts the attributes. The text and the numbers therefore always agree. The lists are in [`CharacterSheet.cs`](../GameLogic/Intrigue/CharacterSheet.cs).
