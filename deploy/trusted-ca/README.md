# Internal certificate authority (optional)

Put the root (and intermediate) certificates of the company's own certificate authority here as one
PEM file named `trusted-ca.pem`. The API and Worker containers then trust servers signed by it: SMTP,
IMAP, LDAPS and any other outbound HTTPS call (ADR-0059). The file is git-ignored.

Leave the folder empty when every server uses a certificate from a public authority.

After adding, changing or removing the file, run `tools/compose.sh up -d --force-recreate api worker`.
