#!/bin/bash
# Makes a certificate for signing ShareX.app on this Mac, once. Run it on the Mac, then build with macos-app.sh.
#
# macOS ties what the user has allowed an app (Screen Recording, Accessibility) to the app's signature. With no
# certificate the signature is the build itself, so every new build is a new app and has to be allowed again, while
# System Settings still shows the old one as allowed. Signed with one certificate, each build is the same app.
#
# The certificate is made here and vouched for by nobody: it says nothing to another Mac, and macos-app.sh is the only
# thing that uses it. The first build asks for the login password to let codesign use the key; choose Always Allow.
#
# usage: bash .github/scripts/macos-signing-identity.sh [name]
#   The name is "ShareX Local" unless given. SHAREX_SIGN_KEYCHAIN and SHAREX_SIGN_KEYCHAIN_PASSWORD put it in a
#   keychain of its own that is made for it, which is how the build check tries this with nobody at the keyboard.
set -euo pipefail

name="${1:-ShareX Local}"
keychain="${SHAREX_SIGN_KEYCHAIN:-}"
password="${SHAREX_SIGN_KEYCHAIN_PASSWORD:-}"

if security find-identity -p codesigning 2>/dev/null | grep -q "\"$name\""; then
    echo "There is a signing certificate named $name already"
    exit 0
fi

tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

cat > "$tmp/certificate.conf" <<CONF
[req]
distinguished_name = subject
x509_extensions = extensions
prompt = no
[subject]
CN = $name
[extensions]
basicConstraints = critical, CA:false
keyUsage = critical, digitalSignature
extendedKeyUsage = critical, codeSigning
CONF

# The system's own openssl: the file a newer one writes is not one the keychain can read
/usr/bin/openssl req -x509 -newkey rsa:2048 -nodes -days 3650 -config "$tmp/certificate.conf" \
    -keyout "$tmp/key.pem" -out "$tmp/certificate.pem" 2> "$tmp/openssl.txt" || { cat "$tmp/openssl.txt" >&2; exit 1; }
/usr/bin/openssl pkcs12 -export -inkey "$tmp/key.pem" -in "$tmp/certificate.pem" -name "$name" \
    -out "$tmp/identity.p12" -passout pass:sharex

if [ -n "$keychain" ]; then
    if [ ! -f "$keychain" ]; then
        security create-keychain -p "$password" "$keychain"
        security set-keychain-settings "$keychain"
    fi
    security unlock-keychain -p "$password" "$keychain"
    # Keychains are searched in a list, and this one has to be on it for codesign to find the certificate
    security list-keychains -d user -s "$keychain" $(security list-keychains -d user | tr -d '"')
    security import "$tmp/identity.p12" -k "$keychain" -P sharex -T /usr/bin/codesign
    security set-key-partition-list -S apple-tool:,apple: -s -k "$password" "$keychain" > /dev/null
else
    security import "$tmp/identity.p12" -P sharex -T /usr/bin/codesign
fi

if security find-identity -p codesigning | grep -q "\"$name\""; then
    echo "Made the signing certificate $name. bash .github/scripts/macos-app.sh signs with it from now on."
else
    echo "The certificate was imported, and the keychain does not list it for signing" >&2
    exit 1
fi
