# Automation IPC

Lets other plugins start Vulcan, AutoGather and vendor runs, track them, and get an event when each one ends.

- Every call is under `GatherBuddyReborn.` and takes at most one argument. Requests and replies are JSON strings.
- A failed call replies `{"ok": false, "error": "..."}` instead of throwing.
- A run only starts while GBR is idle (see `Automation.IsBusy`), one run at a time per part.
- Each run uses a temporary list named `[IPC] <name>`, which is removed when the run ends.
- AutoGather and vendor quantities are targets: the run stops once you have that many.

## Calls

- **Automation**: `ApiVersion`, `IsBusy`, `GetState`
- **Vulcan**: `GetPlan`, `StartList`, `GetStatus`, `GetResult`, `Pause`, `Resume`, `Stop`, `RunFinished` (event)
- **AutoGather**: `CanGather`, `StartList`, `GetRunStatus`, `GetResult`, `Stop`, `RunFinished` (event)
- **Vendor**: `CanBuy`, `StartList`, `GetRunStatus`, `GetResult`, `Stop`, `RunFinished` (event)

`StartList` replies with a `runId`. `RunFinished` sends the result when the run ends, and `GetResult` returns it later by `runId`.

## Requests

- **Vulcan** (`GetPlan`, `StartList`): each recipe needs a `recipeId`, or an `itemId` with an optional `job`, plus `crafts` or `items`. Other options, all off by default: `skipIfEnough`, `skipFinalIfEnough`, `useAllHq`, `retainerRestock`, `repair` (`repairPercent`, default 50), `extractMateria`, and `quickSynth` per recipe.
```
{ "name": "Daily", "recipes": [ { "itemId": 5057, "job": "BSM", "items": 3 } ], "skipIfEnough": true }
```
- **AutoGather** (`StartList`): `exclusive` (default on) turns your other lists off during the run and back on after. `countRetainers` counts retainer stock too.
```
{ "name": "Daily", "items": [ { "itemId": 5111, "quantity": 3 } ] }
```
- **Vendor** (`StartList`): needs Allagan Tools or Allagan Item Search. `gilOnly` (default on) skips items sold for other currencies.
```
{ "name": "Daily", "items": [ { "itemId": 5503, "quantity": 6 } ] }
```

**NOTE**: Vulcan doesn't buy anything. Use `GetPlan` to see which materials it can't gather, and buy those before `StartList`.
