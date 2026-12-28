# ConveyorBelts v2.1: machine roles, default ports per building, tail port, input/output sets

Status: **implemented on feat/machine-roles** (2026-12-28) · Branch: `feat/machine-roles` · Builds on the v2 design
(`2026-12-28-belt-revamp-design.md`); where the two differ, this one wins.

Legend: **[You]** = your requirement or answer. **[Call]** = my decision, open to correction.

## Intent
Laying a belt next to a machine should mostly just work: the right kind of port opens, only as many as needed, and the
player can still set every port by hand **[You]**.

## Goals
1. The mod decides by itself whether a building is a **producer**, a **consumer** or **both**, with an XML override
   for compatibility patches **[You]**.
2. A belt passing a wide building can connect on every touching tile; the role decides which kind of port opens by
   default and how many **[You]**.
3. The **tail** is a port when a producer or storage is behind the belt: static, armless, with its own filter **[You]**.
4. Input and output ports use different texture sets **[You]**.

## Non-goals
- Moving items into or out of workbenches: tables are classed as "both" but open no ports until a bench feature
  **[You: "Recognise only"]**.
- Loading mortars or modded turrets that are not resupplied like fuel (they are classed as consumers; a port opens
  only for what the mod can actually move).
- New art beyond placeholders.

## 1. Roles
`None`, `Producer`, `Consumer`, `Both`, `Storage`.

**Rules are data.** A `ConveyorBelts.MachineRoleDef` names buildings and gives them a role:

```xml
<ConveyorBelts.MachineRoleDef>
  <defName>MyMod_AutoDrill</defName>
  <defNames><li>MyMod_AutoDrill</li></defNames>      <!-- ThingDef names; missing ones are ignored -->
  <thingClasses><li>MyMod.Building_Drill</li></thingClasses>   <!-- class or interface, full name -->
  <compClasses><li>MyMod.CompDrill</li></compClasses>           <!-- comp class, full name -->
  <role>Producer</role>
  <autoOutputs>0</autoOutputs>   <!-- optional: ports opened by default; -1 = the role's default -->
  <autoInputs>1</autoInputs>
  <priority>0</priority>
</ConveyorBelts.MachineRoleDef>
```
A compatibility mod adds a file; it never patches another mod's defs **[Call]**. The highest `priority` wins; at equal
priority a rule naming the def beats one naming a comp, which beats one naming a class, then the earlier-loaded rule
**[Call; changed after review so that any mod rule at the default priority 0 overrides the built-ins, which are
negative]**. A rule may also set `allowAll` (see §2).

Built-in rules (shipped as the same kind of def, so they can be overridden) **[You: turrets, tables; the rest Call]**:

| Building | Role | Opens by default |
|---|---|---|
| storage (anything that is a slot-group parent) | Storage | 1 output |
| turrets | Consumer | 1 output |
| anything with a fuel comp | Consumer | 1 output |
| graves | Consumer | 1 output |
| workbenches | Both | none (recognise only) |
| fermenting barrel | Both | 1 output + 1 input |
| caskets, transport pods (containers) | Producer | 1 input, nothing allowed until set |
| deep drill | Producer | 1 input (opens nothing yet: its products are not reachable) |

**Role and ability [Call]:** a port opens by itself only for what the mod can actually move (v2's "takes" / "gives"
checks). A consumer the mod cannot feed, or a producer whose products it cannot reach, opens nothing; a "both" with
only one ability counts as that one. A building with no rule falls back to its abilities.

## 2. Default ports per building
For a side still in auto, the belt looks at the **run**: the consecutive tiles of its row whose same side faces the
same building. Within a run, counted from the upstream tile:
- outputs open on the first `autoOutputs` tiles, inputs on the last `autoInputs` tiles; where they would overlap, the
  output wins (a single tile beside a barrel is an output, as in v2).
- Role defaults: Consumer 1 out; Producer 1 in; Both 1 out + 1 in; Storage 1 out.
- Other tiles of the run stay Disabled (auto) and can be opened by hand. Auto still ends for a side the moment the
  player changes it.
- Default filter while auto: facing a pure Producer or Consumer the port allows **everything** (the machine limits what
  moves); facing Storage or Both it allows **nothing**, as chosen in v2 **[Call]**. A rule can say otherwise
  (`allowAll`). **Changed after review [Call]:** containers (pods, caskets) and any building without a rule allow
  nothing until set, because their contents are things pawns put there on purpose.

## 3. Tail port
- Exists when the tail is an end (no belt behind), the mod can pull from the building behind, and that building is
  Storage, or a Producer / Both whose rule opens an input by default (so a bench, whose rule opens nothing, gets no
  tail port either). Always an input.
- Items enter at the belt's start whenever there is room there; no arm, no cycle.
- Filter default follows §2: everything behind a producer, nothing behind storage or "both", until the player edits it.
- Config tab: a **Back** block under the belt picture (what it faces, filter button), shown while the tail port
  exists. Copy / Paste include it. It counts as an open port for motor power.

## 4. Textures
| Folder under `Textures/ConveyorBelts/` | Frames | Used for |
|---|---|---|
| `Port/Output/` | `0.png`…`7.png` | side outputs and the front port |
| `Port/Input/` | `0.png`…`7.png` | side inputs |
| `Port/Tail/` | `0.png` | the tail port: static, drawn at the belt's back edge, no arm |

Same rules as v2: 256×256, drawn for a belt heading north, the side sets authored as the front port and turned in
code. Placeholders differ by colour only.

## Approaches considered
| | Approach | Trade-off |
|---|---|---|
| **A (chosen)** | Rules as their own def type, matched by def name, comp or class; built-ins shipped as the same defs. | A compatibility file is a few lines and needs no patching; one more def type to document. |
| B | A mod extension on each building's ThingDef. | Familiar, but every compatibility patch must patch someone else's def, and class-wide rules (all turrets) are impossible. |
| C | Hard-coded type checks only, as in v2. | No XML override, which you asked for. |

## Testing
Unit tests: rule matching order; default-port maths for every role and run length. In game (headless): roles of a
list of Core buildings; a 2-cell shelf and a 2×2 generator beside a line open one port each; tail behind a shelf
(idle until set) and behind a container (flows at once); save/load; a role override def changes a building's role.
On screen (yours): the three port sets and where the tail port sits.
