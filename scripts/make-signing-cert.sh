#!/usr/bin/env bash
# Makes your own code-signing certificate in three steps:
#   1. a certificate authority (CA): a key and a self-signed certificate that vouches for the next one;
#   2. a code-signing key and a certificate signing request (CSR) for it;
#   3. the CA signs the request, giving a code-signing certificate that chains to your CA.
# It also bundles the certificate, its key and the CA into a .pfx, which signing tools (and scripts/publish.sh) use.
#
# Usage: scripts/make-signing-cert.sh [name] [folder]      defaults: brunjes_labs, ~/.ssh
# Writes, in folder:
#   <name>_ca.key, <name>_ca.crt                the CA (valid 10 years). Keep the key safe and offline if you can;
#                                               install the .crt as a trusted root on machines that should trust you.
#   <name>_codesign.key, <name>_codesign.csr    the signing key and its request
#   <name>_codesign.crt                         the code-signing certificate (valid 3 years)
#   <name>_codesign.pfx                         certificate + key + CA; password from $MOTORWERK_PFX_PASSWORD (default none)
# It never overwrites: if any of these files exist, it stops.
#
# Windows only trusts the signature on machines that trust your CA; for the public you'd need a certificate from a
# commercial CA instead. Keys are written unencrypted, readable only by you.
set -euo pipefail
NAME="${1:-brunjes_labs}"
DIR="${2:-$HOME/.ssh}"
LABEL="$(echo "$NAME" | tr '_-' '  ')"
CA="$DIR/${NAME}_ca"
CS="$DIR/${NAME}_codesign"
PASSWORD="${MOTORWERK_PFX_PASSWORD:-}"

mkdir -p "$DIR"
for file in "$CA.key" "$CA.crt" "$CS.key" "$CS.csr" "$CS.crt" "$CS.pfx"; do
  if [ -e "$file" ]; then
    echo "$file already exists; not overwriting anything. Pick another name or move the old files." >&2
    exit 1
  fi
done
umask 077

# 1. The CA: may sign certificates (but not other CAs), nothing else.
openssl req -x509 -newkey rsa:4096 -sha256 -noenc -days 3650 \
  -keyout "$CA.key" -out "$CA.crt" -subj "/O=$LABEL/CN=$LABEL Root CA" \
  -addext "basicConstraints=critical,CA:TRUE,pathlen:0" \
  -addext "keyUsage=critical,keyCertSign,cRLSign" \
  -addext "subjectKeyIdentifier=hash"

# 2. The code-signing key and its request.
openssl req -new -newkey rsa:4096 -sha256 -noenc \
  -keyout "$CS.key" -out "$CS.csr" -subj "/O=$LABEL/CN=$LABEL Code Signing"

# 3. The CA signs the request as a code-signing certificate.
EXTENSIONS="$(mktemp)"
trap 'rm -f "$EXTENSIONS"' EXIT
cat > "$EXTENSIONS" <<EOF
basicConstraints = critical, CA:FALSE
keyUsage = critical, digitalSignature
extendedKeyUsage = critical, codeSigning
subjectKeyIdentifier = hash
authorityKeyIdentifier = keyid, issuer
EOF
openssl x509 -req -sha256 -days 1095 -in "$CS.csr" -CA "$CA.crt" -CAkey "$CA.key" -set_serial "0x$(openssl rand -hex 16)" \
  -extfile "$EXTENSIONS" -out "$CS.crt"

openssl pkcs12 -export -inkey "$CS.key" -in "$CS.crt" -certfile "$CA.crt" -name "$LABEL Code Signing" \
  -passout "pass:$PASSWORD" -out "$CS.pfx"
chmod 644 "$CA.crt" "$CS.crt" "$CS.csr"

openssl verify -CAfile "$CA.crt" -purpose codesign "$CS.crt"
echo "Made:"
echo "  CA:           $CA.crt (key: $CA.key)"
echo "  request:      $CS.csr (key: $CS.key)"
echo "  certificate:  $CS.crt, valid until $(openssl x509 -in "$CS.crt" -noout -enddate | cut -d= -f2)"
echo "  for signing:  $CS.pfx"
