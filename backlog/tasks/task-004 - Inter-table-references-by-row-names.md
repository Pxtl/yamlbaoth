---
id: TASK-004
title: Inter-table references by row-names
status: To Do
assignee: []
created_date: '2026-12-18T19:58:39Z'
updated_date: '2026-12-30T20:48:32Z'
labels: []
dependencies:
  - TASK-001
  - TASK-002
  - TASK-014
type: feature
ordinal: 4000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
A table can define a field or fields as "is-row-name".  They will become a row's "name" for non-hierarchical FK relationships.  This mechanism is *not* used for parent/child relationships.

On the "table" declaration in ybind, an FK can be defined in two ways:|

On a "field", it can be defined as "foreign-key" and then use a table-alias, ie `field column:MyTableID; foreign-key=MyTable`.  Yamlbaoth will assume that the given column corresponds to the single primary key column of the target table.  If the target table does not have a single primary key, error.

Alternately, the foreign-key member need not be a simple table name, but instead can be defined as a `ForeignKey` object, which contains a `table-name` member (corresponding to another table's name), and a `relation` member (with the commensurate from/to tuple as seein in the hierarchy stuff). If a foreign-key object is created instead of simply referencing a table-name, a `name` must be provided and the `column` member cannot be set.

The yaml record for a row that has a foreign-key relation will log the field by its target row's calculated *row-name* instead of logging the individual column values.  If the `row-name` is composite, it will be logged as a child object of the field name in the ybds file.

If the field has IsFileName and there are multiple IsFileName columns (either within the foreign-table's IsRowName fields or because of other IsFileName fields), it will be converted to filename in the form `{{{field.name}}}.{{{foreignKeyTable.RowNameFieldName}}}={{{value}}}` (this is pseudocode but you get the idea).  Otherwise, as always for IsFileName, only the value is used... in this case that "value" is the foreign table row's RowName.

### Direction (This / Target)
- **`This`** = the columns in the **current** (referencing) table.
- **`Target`** = the columns in the **target** (referenced) table.
- The link is `current.This == target.Target`.
- The field logs the **target's** calculated *row-name* (above), not its columns.
- The simple (table-alias) form is the degenerate `This` = one column / `Target` = the target's single primary key case.

### Naming
Serialized as a type-specific wrapper (`This`/`Target`) over a shared relation base class (see the Relation naming note in TASK-014).

### Resolution (in the data-tree, not the DB)
Resolved against the target table's rows, which must already be on disk (exported/imported first). Hashtables are used:
- **Export** (target already on disk): load the target into a hashtable keyed by the target's **`Target`** tuple → value = target's **Name**. For each current row: compute the **`This`** tuple, look it up, and write the target **Name** as the field value.
- **Deploy** (target already on disk): load the target into a hashtable keyed by the target's **Name** → value = the target's **`Target`** tuple. For each current row: the field value is the target **Name** → look it up → set the current **`This`** columns.

### Layering constraint
Because resolution happens in the data-tree, a table may only reference tables in a layer it **depends on** (those layers are exported/imported first, so the target is on disk). Within a layer, tables are ordered topologically so the referenced table precedes the referencing table.

### Pipeline dependency
This depends on TASK-014 (the `YbRawTable` + order-aware pipeline-stage refactor of the Exporter/Deployer), which provides the ordered stages and the `YbRaw` intermediate these lookups operate on.
<!-- SECTION:DESCRIPTION:END -->

## Definition of Done
<!-- DOD:BEGIN -->
- [ ] #1 build succeeds without warnings
- [ ] #2 automated test coverage of new functionality
- [ ] #3 automated tests pass
<!-- DOD:END -->
