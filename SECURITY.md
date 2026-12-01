# Security Policy

## Supported versions

| Version | Supported |
|---------|-----------|
| 1.x     | ✅        |

## Reporting a vulnerability

Context Menu tools operate on the Windows registry, so we take security reports seriously.

**Please do not open a public issue for security vulnerabilities.**

Instead, use GitHub's private vulnerability reporting on this repository, or contact the
maintainers through the repository's security advisories page:
https://github.com/Taxperia/contextmenu-studio/security/advisories/new

Please include:

- A description of the vulnerability and its impact
- Steps to reproduce or a proof of concept
- The version/commit you tested against
- Any suggested mitigation

We aim to acknowledge reports within 5 business days and will keep you informed of progress
toward a fix and a coordinated disclosure date.

## Scope notes

The following are considered security-relevant in this project:

- Registry write escalation beyond the documented elevated helper flow
- Unvalidated execution of commands imported from profile files
- Backup/restore mechanisms writing outside their scoped keys
- Update downloads failing signature/hash verification

The following are explicitly **out of scope**:

- Social engineering of users into running malicious commands they created themselves
- Issues in third party applications whose menu entries ContextMenu Studio merely displays
