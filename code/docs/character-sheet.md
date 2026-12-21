# Character sheets

Every general, lord, fili and spy has a character sheet. It has two jobs: the attributes drive the rules, and the written parts tell the AI who this person is.

The sheet has four parts:

| Part | Changes during play? | Who sees it |
|---|---|---|
| Background | no | their ruler, the AI |
| Personality | no | their ruler, the AI |
| Attributes, 1 to 10 | no | their ruler, the rules, the AI |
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

## How a sheet is made

An origin (one of five for each kind of person), a quirk and a temperament are rolled, and each shifts the attributes. The text and the numbers therefore always agree. The lists are in [`CharacterSheet.cs`](../GameLogic/Intrigue/CharacterSheet.cs).
