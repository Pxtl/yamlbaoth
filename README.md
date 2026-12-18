# yamlbaoth

yamlbaoth is a system for exporting/importing fixture/seed/example data in
human-friendly yaml to/from SQL databases.  This project is still nascent so
most of this document is describing future/planned functionality.

## Introduction

The intention is that it would be used in a CI pipeline.  It can be leveraged as
a library or as a command-line tool (implemented using System.CommandLine).
It's inspired by mirhagk's abandoned "dbsync" project.  Like "dbsync" it will be
implemented using C# (dotnetstandard 2.0 for now, moving to latest .net when
dotnet 4.X is officially sunset).

## Design

### Commands

export, deploy, update-ybind-schema (hidden command only used when building
yamlbaoth itself). `deploy` will support a `--dry-run` `-n` for pre-flight
checking.  Maybe `export` will too, since it's possible that errors could happen
during export (eg incorrect metadata).

### ybind.yaml

The main config file of a yamlbaoth project is a `ybind.yaml` file (or
`databasename.ybind.yaml`), which defines a yamlbaoth project. This will include
default connection strings, choose which database-provider to use, lists of
tables, a relative-path to the folder full of file-data, which column(s) is/are
the "name" and "key" for a given row, and information about preferred approach.

Ybind object members are `kebab-case`, and their corresponding C#/dotnet
properties will be in typical `CamelCase`. Most object members will support a
simple "string" mode or a complex "object" mode, for example a table column that
is just declared as string will be assumed to be a non-key handleable as a
nullable unknown-type data-column (unless its' the first declared column and
ends with "id" in which case it's assumed to be the lone primary key).

Tables must be declared in `table: schema.tablename` form, but will be
implicilty named just `tablename` when storing them on filesystem. yamlbaoth
will error out if table names are not unique within their directory. Users can
override the name with the `name` member.

a ybind.yaml has

- yamlbaoth-version (semver)
- schema-file-reference (may not be a property but a comment or whatever
  standard is for yaml+json-schema).
- layers (name, depends-on, is-default, is-directory)
  - tables (table, name, do-auto-columns, do-schema-directory, subdirectory,
    do-table-directory (in that order), do-insert, do-update, do-delete (bools
    all default true))
    - fields (mostly equivalent to columns) (column (implicitly name), name,
      is-primary, is-filename, is-row-name, do-publish, do-export (both default
      true), do-ignore (if true do-deploy & do-export set false), is-nullable,
      type, is-unique)
    - unique-keys (tuples of column names that are known represent a unique key,
      a single-column unique-key is identical/redundant with is-unique)
    - children (to define another table within table that will be represented in
      the ybds files as nested objects)
- database (provider, connection-string, strategy) - all these are defaults-only
  and can be overridden in cli.

yaml *does* support json schema, although the preferred syntax for how to
reference the schema file is different from yaml. Yamlbaoth will provide a
json-schema file.

#### Columm types

Column datatypes are treated as *constraints*, and the undeclared "unknown-type"
type will be the assumed default.

### The yamlbaoth Data Tree

Yamlbaoth's data-storage yaml files are not intended to be a raw dump of tables,
but rather a human-friendly editable directory tree of files called a "data
tree". That means wherever possible "names" will be used instead of PKs for
describing relations between rows, child objects will be nested into parents,
large objects will be stored as separate files (instead of One Big File), files
can optionally be partitioned by a value, and binary data will be stored in
alternate file formats (eg: a .png blob would be stored as .png files based on a
filename column and binary column).

Each individual yaml file would be stored as `{{name}}.ybds.yaml` ("ds" is
for dataset).

### Yamlbaoth Objects

#### Rows and Tables and Columns

The filename is part of the `.ybds.yaml` about content about the data-rows -
data stored in the filename need not be stored within the file. It defines the
table, or possibly even the individual row the table represents with the
escaped-name of the row as prefix (eg `administrator@account.ybds.yaml`).

If multiple columns are encoded into the name, they are encoded in querystring
format, eg:

```
firstname=martin&lastname=zarate@account.ybds.yaml
```

If only one filename-encoded column exists it will not use the querystring
key=value format, instead just `value@tablename.ybds.yaml`.

The file may contain a single record and its children, or a list of records if
exporting using non-unique columns (or with no filename-grouping at all).

Configuring how/which columns of a table are stored within the filename would be
done in the ybind.yaml file.  Maybe have `column.IsFilename` vs
`column.ToFilename` flag on the column entry in the where `IsFilename` means the
filename master copy of the escaped data (128 char filename limit, yamlbaoth
will throw an error if it tries to write a longer file), while `ToFilename` is a
redundant write-only copy of the data is stored in the filename, which could be
truncated if it's too long.

`IsFilename` first, `ToFilename` is a future enhancement.

`column.IsDirectory` is similar to `column.IsFilename` but for dirs.

#### Database Providers

Yamlbaoth would need to have some abstraction on the data-layer in order to
support different database products. MS-SQL, SqlLite, etc. Even alternate
deployment strategies to the same DB (eg: compile all the layers and target data
together in memory before deploying using individual DML commands vs deploy them
live in layer-order vs using a single giant MERGE statement per-table) could be
implemented as separate strategy provider objects.

#### Table Templates

Later on things may get tricky where there are questions whether some config
should be defined per-table vs per-layer vs per-databaseprovider. Like if
there's a table where the user wishes to have no-deletion only at the "fixture"
layer. Tentative: Create a `TableTemplate` configuration and tables or layers
can reference a "template", and all tables automatically get those settings.

#### Layers

"Data Tree" will also contain multiple "layers", such as "fixture" for immutable
static data (which, during a migration to a new version, would be expected to be
re-deployed), and "seed" for initialization data that would only be deployed on
first deployment, and "example" for test data that would be automatically
deployed to manual-testing or demo servers.  These layers and terminology would
probably not be enforced (unless there's a good reason to?) and instead would
have user-defined names, but "fixture", "seed", and "example" are be recommended
defaults.

`layer.IsDirectory` controls whether the layer is stored at the root of the tree
or is stored in a layer-name subdirectory. `layer.IsDirectory` is `false` by
default if there is only one layer, and *must* be true (error otherwise) if
there is more than one layer.

Choosing which layers to deploy would be part of invoking the yamlbaoth tool.

Each layer can define `layer.IsDefault` (if true, that layer is included in
default deployments) and dependencies upon other layers (this other layer *must*
be deployed before deploying the chosen layer) where the layer is defined in the
ybind file.

## Architecture

### Assemblies

Separate core and cli assemblies are needed because a client may wish to have
yamlbaoth load the data into memory and convert it into C# pocos for Entity
Framework.

### Case-sensitivity

yamlbaoth is case-sensitive within its ybind file (but not when interacting with
case-insensitive filesystems) *but* enforces disallowing two of the same objects
to be declared with different cases to prevent the confusion that comes from
case-sensitivity *and* will have case-sensitivity-specific error codes to ease
debugging mismatched-case issues.

## Name

The name is reference to Yaldabaoth "the foolish one" of Gnosticism: the creator
of the inferior physical world as a poor copy of the spiritual world.  Also
inspired a little bit by the name "Yabalchoath" from Kill Six Billion Demons.