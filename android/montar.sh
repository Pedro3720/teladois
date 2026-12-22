#!/usr/bin/env bash
# Monta o APK sem assinatura. Precisa de ANDROID_HOME, kotlinc, zip e Java 17 ou mais novo (o GitHub Actions tem tudo).
# Saída: android/build/saida/TelaDois-sem-assinatura.apk e apksigner.jar (para assinar no PC do Pedro)
set -euo pipefail
cd "$(dirname "$0")"
FERRAMENTAS="$ANDROID_HOME/build-tools/36.0.0"
ANDROID_JAR="$ANDROID_HOME/platforms/android-36/android.jar"
rm -rf build && mkdir -p build/dex build/saida
kotlinc src -cp "$ANDROID_JAR" -jvm-target 11 -include-runtime -d build/classes.jar
"$FERRAMENTAS/d8" --release --min-api 29 --lib "$ANDROID_JAR" --output build/dex build/classes.jar
"$FERRAMENTAS/aapt2" link -o build/base.apk --manifest AndroidManifest.xml -I "$ANDROID_JAR" \
  --min-sdk-version 29 --target-sdk-version 36 --version-code 1 --version-name 0.1.0
(cd build/dex && zip -q ../base.apk ./*.dex)
"$FERRAMENTAS/zipalign" -f 4 build/base.apk build/saida/TelaDois-sem-assinatura.apk
cp "$FERRAMENTAS/lib/apksigner.jar" build/saida/
"$FERRAMENTAS/aapt2" dump badging build/saida/TelaDois-sem-assinatura.apk | grep -E "^(package|minSdk|sdkVersion|targetSdk|launchable)"
