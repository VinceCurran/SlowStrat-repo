# Units

Everything that can stand on the map. People have more detail in [npcs.md](npcs.md).

| Unit | In play? | How you get one | Moves | Seen by rivals | Fights |
|---|---|---|---|---|---|
| King | yes | `join [name]` | no, stays at the seat | the seat is public | no |
| Lord | yes | come with the kingdom | yes | yes | in a rebellion |
| General | yes | `recruit general`, one per kingdom | yes | yes | stops messengers by force, drives off raiders, fights in a rebellion |
| Fili | yes | `recruit fili`, 15 oz | yes | yes, openly | no |
| Spy | yes | `recruit spy`, 20 oz | yes | no, unless caught | no |
| Messenger | yes | one for each message | yes, on their own | no | no, but can be stopped, robbed or copied |
| Army | **not yet** | no command raises one | would follow orders to stop messengers, but can't march | yes, with its size | no |

Speed is the same for all of them: the travel time of the road, usually one game-day for each tricha cét.

## Gaps

- **Armies** exist in the code with a size, but no player can raise one, and they have no march orders.
- **There are no battles** between kingdoms, and land can't be taken.
- **War and peace** aren't tracked.
