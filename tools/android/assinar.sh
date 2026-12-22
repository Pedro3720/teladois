#!/usr/bin/env bash
# Assina o APK com a chave deste PC, criada na primeira vez em ~/.teladois-android (fora do git).
# A senha é sorteada, fica num arquivo ao lado da chave e nunca aparece na tela.
# Uso: bash tools/android/assinar.sh <apk sem assinatura> <apksigner.jar> <apk de saída>
set -euo pipefail
[ $# -eq 3 ] || { echo "uso: assinar.sh <apk> <apksigner.jar> <saida>"; exit 2; }
PASTA="$HOME/.teladois-android"
CHAVE="$PASTA/chave.p12"
SENHA="$PASTA/senha.txt"
nativo() { if command -v cygpath >/dev/null; then cygpath -m "$1"; else echo "$1"; fi; }
if [ ! -f "$CHAVE" ]; then
  mkdir -p "$PASTA"
  (umask 077; openssl rand -hex 24 > "$SENHA")
  keytool -genkeypair -alias teladois -keyalg RSA -keysize 3072 -validity 10000 -storetype PKCS12 \
    -keystore "$(nativo "$CHAVE")" -storepass:file "$(nativo "$SENHA")" -dname "CN=TelaDois" >/dev/null
  echo "chave nova criada em $PASTA"
fi
mkdir -p "$(dirname "$3")"
java -jar "$(nativo "$2")" sign --ks "$(nativo "$CHAVE")" --ks-key-alias teladois \
  --ks-pass "file:$(nativo "$SENHA")" --out "$(nativo "$3")" "$(nativo "$1")"
java -jar "$(nativo "$2")" verify "$(nativo "$3")"
echo "ok: $3"
