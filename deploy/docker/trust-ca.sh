#!/bin/sh
# Entrypoint of the API and Worker images (ADR-0059). When the operator puts an internal CA file in
# deploy/trusted-ca/, adds its certificates to the system roots through SSL_CERT_FILE, then starts the
# command. .NET on Linux reads SSL_CERT_FILE through OpenSSL, so SMTP, IMAP, LDAPS and HTTPS all trust it.
# Without the file the command starts unchanged.
set -eu

TRUSTED_CA_FILE=/trusted-ca/trusted-ca.pem
SYSTEM_BUNDLE=/etc/ssl/certs/ca-certificates.crt
PEM_HEADER='-----BEGIN CERTIFICATE-----'

if [ -f "$TRUSTED_CA_FILE" ]; then
  count="$(grep -c -- "$PEM_HEADER" "$TRUSTED_CA_FILE" || true)"
  if [ "$count" -eq 0 ]; then
    echo "trust-ca: $TRUSTED_CA_FILE holds no PEM certificate; fix or remove it" >&2
    exit 1
  fi
  bundle_dir="$(mktemp -d)"
  cat "$SYSTEM_BUNDLE" "$TRUSTED_CA_FILE" > "$bundle_dir/ca-bundle.pem"
  SSL_CERT_FILE="$bundle_dir/ca-bundle.pem"
  export SSL_CERT_FILE
  echo "trust-ca: trusting $count certificate(s) from $TRUSTED_CA_FILE" >&2
fi

exec "$@"
