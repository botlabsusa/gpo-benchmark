# Scoring

GPO Benchmark compares a candidate (a GPO export or the local PC) with one bundled Microsoft Security Compliance Toolkit (SCT) baseline and produces two views:

- **High-impact score** - a weighted score over the 26 high-impact settings in the scoring catalog. Microsoft's own baseline scores 100.
- **Full baseline match** - how many of all the baseline's rules (426 for Windows 11 26H2 v2) are present with the same value.

The method is the one approved for the project: row points 0 / 1 / 1.5 / 2 / 3, category weights, Account policy unscored, total renormalised over 90.

## 1. Points per high-impact row

| Points | Meaning (from the catalog) |
|---|---|
| 0 | Control removed or explicitly disabled |
| 1 | Weakened but partly mitigated |
| 1.5 | Control on but without UEFI lock (Microsoft ships it with the lock) |
| 2 | Matches Microsoft baseline posture |
| 3 | Stronger than Microsoft |

Each catalog row is one of three kinds:

- **registry** - looks up one or more registry key/value pairs in the candidate.
- **secedit** - looks up a security-template item (for example row 7, "Deny access to this computer from the network").
- **gpo_presence** - checks whether a whole GPO with a given name is in the candidate (rows 8 and 21).

### Generic registry rule

For rows without a special rule: if the candidate value equals the expected value the row is Match (2). If both are integers, the candidate is larger than the expected value, and the row is not row 5, it is Stronger (3). Otherwise it is Weakened (1). If the candidate does not contain the setting at all and Microsoft's baseline does, it is Removed (0). If neither contains it, the row is "Match (not configured)" (2). If the catalog marks a row `not_in_ms` (row N1) the row scores Match (not configured) (2) when absent and Stronger (3) when present.

### Special rows

The special cases are keyed by catalog row id. Names and registry values below are taken from the catalog file.

| Row | Setting (catalog) | Registry value | Rule |
|---|---|---|---|
| 1 | User Account Control: Configure type of Admin Approval Mode | `TypeOfAdminApprovalMode` | `2` = Match (2); `1` = Weakened (1); anything else = Removed (0). |
| 2 | Mandate the minimum version of SMB (Lanman Server) | `MinSmb2Dialect` | `768` = Match (2); `>= 785` = Stronger (3); `> 0 and < 768` = Weakened (1); otherwise Removed (0). |
| 3 | Mandate the minimum version of SMB (Lanman Workstation) | `MinSmb2Dialect` | Same as row 2. |
| 5 | Configure NetBIOS settings (DNS Client) | `EnableNetbios` | Generic rule, but a larger number is never counted as Stronger. |
| 7 | Deny access to this computer from the network (secedit) | - | Match (2) if the candidate's value contains the catalog's expected SID text. Stronger (3) if it also contains `*S-1-5-32-546` and has more `*` entries than the expected value. Not found = Missing (0); otherwise Weakened (1). |
| 8 | Credential Guard GPO (entire GPO) | - | GPO-name contains "Credential Guard": present = Match (2), absent = Removed (0). |
| 10, 11, 12, 13 | HVCI, Credential Guard Configuration, LSASS as protected process, LSA Protection (MS Security Guide) | `HypervisorEnforcedCodeIntegrity`, `LsaCfgFlags`, `RunAsPPL` | `1` (with UEFI lock) = Match (2); `2` (without UEFI lock) = Without UEFI lock (1.5); `0` or empty = Disabled (0); otherwise Weakened (1). |
| 14 | Configure Attack Surface Reduction rules | `ExploitGuard_ASR_Rules` | Present = Match (2); absent = Removed (0). Only presence is checked, not the rule contents. |
| 20 | Configure Windows Defender SmartScreen (Explorer) | `ShellSmartScreenLevel`, `EnableSmartScreen` | `Block` = Match (2); `Warn` = Weakened (1); otherwise Removed (0). |
| 21 | Domain Security GPO (entire GPO) | - | GPO-name contains "Domain Security". The row is **unscored** (no points). |
| N2 | Network security: LDAP client signing requirements | `LDAPClientIntegrity` | `1` = Match (2); `2` = Stronger (3); otherwise Weakened (1). |

(The remaining rows use the generic rule.)

## 2. Category scores

The catalog defines eight categories:

| Key | Category | Weight | Scored |
|---|---|---|---|
| cred | Credential protection | 20 | yes |
| auth | Authentication (NTLM/Kerberos/LDAP) | 15 | yes |
| net | Network protocols / SMB | 15 | yes |
| exp | Exploit / attack surface (ASR, VBS) | 15 | yes |
| user | User/admin control (UAC, SmartScreen) | 10 | yes |
| rdp | Remote access / RDP | 10 | yes |
| data | Data protection (BitLocker/USB) | 5 | yes |
| acct | Account policy | 10 | **no** |

For each scored category:

```
category score = 100 x (sum of row points in the category) / (2 x number of rows in the category)
```

rounded to 1 decimal. The divisor is `2 x rows`, the points Microsoft gets for a match on every row, so Microsoft scores 100 and rows scored Stronger (3) can push a category above 100. Rows with no points (unscored) are left out of both sums. A category with no scored rows gets `null`.

## 3. Overall score

```
overall = sum(category score x weight) / sum(weights of all scored categories)
```

rounded to 1 decimal. Account policy is always excluded (`ScoringEngine` also forces it off). The scored weights are 20 + 15 + 15 + 15 + 10 + 10 + 5 = **90**, which is why the total is "renormalised over 90".

A scored category whose score is `null` (no scored rows) adds nothing to the numerator, but its weight **stays in the denominator**. It therefore lowers the overall score rather than being ignored.

Because of the Stronger level the overall score can exceed 100.

## 4. Full baseline match

Every rule in the chosen baseline is compared with the candidate:

- registry and security-template-registry rules are matched on registry key and value name;
- security-template rules on the item name;
- audit rules on the subcategory GUID.

A rule is **Match** if the candidate has it with the same data, **Different** if the candidate has it with other data, and **Missing** if the candidate does not have it.

```
match percent = 100 x matched / total
```

The full-baseline rows are listed separately from the high-impact rows in the report. They do not feed the overall score.

## 5. Worked example (verified by `scripts/verify/verify-gpo-benchmark.sh`)

- Microsoft stock baseline compared with itself: overall **100**, full baseline 426 of 426 (100%).
- A copy with three existing Microsoft DWORD values changed to other legal values (rows 1, N4 and 17 each go Weakened, 1 point): overall **93.3**, category scores cred 100, auth 87.5, net 100, exp 100, user 75, rdp 83.3, data 100; full baseline 423 of 426 matched, 3 different.

## Known limitations

- The row-specific rules are keyed by catalog id (1, 2, 3, 5, 7, 8, 10-14, 20, 21, N2). A new catalog with different ids would fall back to the generic rule.
- For rows with two registry lookups (catalog rows 16 and 20), the reported registry key can be the second lookup's key even when the first one matched (see the review triage in this folder).
