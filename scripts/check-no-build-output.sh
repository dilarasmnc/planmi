#!/usr/bin/env bash
# Repoda build çıktısı veya gizli dosya izlenmediğini doğrular (CI'da ve push öncesi çalıştırın).
set -euo pipefail
bad=$(git ls-files | grep -E '(^|/)(bin|obj|node_modules|dist|TestResults|publish)/|project\.assets\.json$|\.nuget\.(cache|dgspec\.json|g\.props|g\.targets)$|(^|/)\.env$|local\.settings\.json$' || true)
if [ -n "$bad" ]; then
  echo "HATA: Repoda olmaması gereken dosyalar izleniyor:"; echo "$bad"; exit 1
fi
echo "OK: build çıktısı veya .env izlenmiyor."
