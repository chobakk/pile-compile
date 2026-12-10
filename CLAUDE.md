# Working rules for this repo

This repo is public. Company data, names, logins and machine paths stay out of it (see `.gitignore`).

## Always
- Reply in English unless asked for Persian in the current chat. Messages mix Persian, English and
  Persian-keyboard typos on English keys: decode them, don't ask.
- Work in ponytail mode, level ultra (`.claude/skills/ponytail/SKILL.md`): smallest complete change, push back
  on parts the need doesn't justify, end each reply with one or two lines on what you skipped and any risk.
- Use the napkin skill (`.claude/skills/napkin/SKILL.md`): keep `.claude/napkin.md` as a curated runbook of
  recurring gotchas, not a log.
- Short, plain answers. Give a recommendation, not a survey of options.

## App rules
- About window: developer name and company line, email, phone, app version, update-checker version, short
  description, and a second tab with the last 10 changes. Never write "Powered by Claude" anywhere.
- Sign-in screen: white 340px card on a light background, company logo, title, subtitle, Username, Password,
  "Remember me on this PC", database status + version line, full-width Sign in button, "Connection..." button.
- Release notes are written for end users, not developers.
- Pile Compile updates ship only the app, never the data package.

## Safety
- Never delete anything from the shared drive Z: (the project NAS), in scripts, moves or cleanup steps.
- Confirm deletes, overwrites of shared files and other hard-to-reverse actions first.
- On the office PC, antivirus quarantines new exes outside `D:\CLAUDE`: builds stay in `D:\CLAUDE`, never the Desktop.
- SQL procedure changes are not part of app auto-update: they are applied by hand with a rollback script.

## Out of reach
The SQL server, Z: and the office PC are on the office network. Ask for data or files to be pasted when needed.

## Skills in `.claude/skills/`
napkin, ponytail (+ audit, debt, gain, help, review), unslop.
