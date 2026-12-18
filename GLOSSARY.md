# Umbraco.Deploy.Automate

The integration between Umbraco Deploy and Umbraco Automate: Deploy carries Automate's entities between environments, Deploy's events become Automate triggers, and Automate actions call Deploy.

## Deploy transport

**Disk entity type**:
An entity type Deploy keeps as schema in `.uda` files and restores from them, never queued or partially restored. Workspaces and connections are disk entity types; before v19, all four Automate entity types were.
_Avoid_: schema type

**Transfer entity type**:
An entity type editors queue for transfer, restore or partially restore, like content. Automations and workspace groups are transfer entity types; before v19, all four Automate entity types were.
_Avoid_: content type (clashes with CMS document types)

**Signature**:
Deploy's stored checksum and dependency list of an entity's artifact, kept per environment.
_Avoid_: checksum (the checksum is only part of it)

**Deploy operation**:
Work Deploy itself does on an environment: a restore, partial restore, import, export, schema read from disk or Environment API apply. Only Deploy refreshers and cache refreshers react to the changes it makes.
_Avoid_: deployment (also means a Cloud git deployment)

**Deploy refresher**:
A handler that keeps an entity's `.uda` file and signature in step with its saves and deletes, including those made by a Deploy operation.
_Avoid_: refresher handler, cache refresher (a CMS concept that clears caches)
