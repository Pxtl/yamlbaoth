---
id: TASK-014
title: YbRawTable intermediate + order-aware pipeline stages
status: Done
assignee: []
created_date: 2026-12-30 20:48:32
updated_date: 2027-01-01T20:27:23Z
labels: []
dependencies:
  - TASK-001
  - TASK-002
  - TASK-005
type: feature
ordinal: 14000
---

## Description
<!-- SECTION:DESCRIPTION:BEGIN -->
Introduce an intermediate `YbRawTable` representation and restructure the *existing* Exporter (export, DB → ybds) and Deployer (import, ybds → DB) into order-aware pipeline stages that pass through `YbRaw`, so that cross-table references can later be resolved in the data-tree (outside the DB) by TASK-004.

This is a structural refactor of the existing pipeline into `YbRaw` → `YbDs` stages; the final ybds/DB output is unchanged.

### `YbRawTable` / `YbRawRow`
- A raw dump of one yamlbaoth table: a per-table schema + flat rows, in a form convenient for reference lookups.
- A row is a flat `YbRawRow` keyed by **column name** (not field name), distinct from the data-tree's field-name-keyed `YbdsRow` (which carries nested children). `YbRawRow` is flat — child rows live at the table level, not per row.
- For a single-tier ybds with no column aliases, `YbRawTable` is equivalent to the `YbDsTable`.

### Ordered "shopping list"
Convert the ybind into an ordered list of (schema-qualified table-reference, column-set), ordered so dependencies come first:
- **Across layers:** a layer's tables come after the layers they depend on.
- **Within a layer:** topological order so a referenced table precedes the referencing table.
- **Child tables:** ordered by their `Child` relation columns, then by PK.

### Relation naming
The relation representations should be type-specific serialized wrappers over a shared base class (so the tuple logic is reused), with names specific to each relation type:
- **Child** (parent/child) relations: `Child` / `Parent`.
- **Inter-ybds** relations: `This` / `Target` (see TASK-004).

### Export pipeline (restructure existing Exporter)
1. ybind → ordered shopping list of (table-reference, columns).
2. Export each into a `YbRaw` (children ordered `Child`-then-PK).
3. Iterate the `YbRaw` tables to convert them into YbDs files (the current ybds output).

### Import pipeline (restructure existing Deployer)
1. ybind → ordered list of (table-reference, columns).
2. In order, load each table's ybds into a `YbRaw` (children ordered `Child`-then-PK).
3. Iterate the ybind tables as a recursive k-way / streaming-merge-join down parent → child (N levels of children), deploying each.

This is a prerequisite for TASK-004 (inter-ybds references), which adds the `This`/`Target`-tuple + data-tree hashtable resolution on top of these stages.
<!-- SECTION:DESCRIPTION:END -->

## Definition of Done
<!-- DOD:BEGIN -->
- [x] #1 build succeeds without warnings
- [x] #2 automated test coverage of new functionality
- [x] #3 automated tests pass
<!-- DOD:END -->

> Done (2027-01-01): the raw-table row is now a distinct flat `YbRawRow`
> (column-name-keyed), no longer a repurposed data-tree `YbdsRow` (PR #18);
> `RowValueComparer.CompareRows` is generalized to compare value-dictionaries.
