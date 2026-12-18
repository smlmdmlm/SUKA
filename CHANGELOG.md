# SUKA release notes

## 0.9.3 · Blender 0.11.3 · 2026-12-18

SUKA is the Apocars fork maintained by smlmdmlm. It retains the Apocars install paths and save IDs.

### Players

- Reuse donor lookups during vehicle assembly and copy only the chassis branches needed by the vehicle.
- Reduce temporary mesh buffers and repeated checks when loading fitted models.
- Reuse headlight material lists and avoid temporary strings when checking fitted parts.
- Keep the missing-car protection introduced in 0.9.1. The filter now scans fewer bytes and compacts retained records in one pass. Vehicle IDs are unchanged.

### Authors

- Blender validates fitted groups with one hierarchy index per operation. Mesh extraction uses bulk reads. Background tools can finish even when their output exceeds a pipe buffer.
- Edited cars are checked every second. Allow up to five seconds for discovery of a new ID.
- Shared ZIPs include project and dependency notices. Builds generate a SHA-256 manifest.
- Install the updated extension to bundle the new runtime in future exports. Existing cars do not need a new export.

### Compatibility

Keep one shared runtime installed. Gear levers remain stock. Missing car handling does not restore overwritten saves or guarantee recovery of parts from removed cars. Back up saves before testing.
