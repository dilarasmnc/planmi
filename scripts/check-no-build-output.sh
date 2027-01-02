#!/usr/bin/env bash
# Repo temizliği (CI'da ve push öncesi çalıştırın):
#  1) build çıktısı, gizli dosya veya Android imza anahtarı izlenmiyor,
#  2) yalnızca harf büyüklüğüyle ayrılan dosya/klasör adı yok (Windows ve macOS bunları karıştırır).
set -euo pipefail
bad=$(git ls-files | grep -E '(^|/)(bin|obj|node_modules|dist|TestResults|publish)/|project\.assets\.json$|\.nuget\.(cache|dgspec\.json|g\.props|g\.targets)$|(^|/)\.env$|local\.settings\.json$|(^|/)(\.dart_tool|\.gradle|\.kotlin)/|^mobile/(.*/)?build/|(^|/)(local|key)\.properties$|\.(apk|aab|jks|keystore)$' || true)
if [ -n "$bad" ]; then
  echo "HATA: Repoda olmaması gereken dosyalar izleniyor:"; echo "$bad"; exit 1
fi
echo "OK: build çıktısı, .env veya imza anahtarı izlenmiyor."

# Tam yollar ve klasörler karşılaştırılır. JS/TS dosyaları uzantısız da karşılaştırılır, çünkü import'larda uzantı yazılmaz:
# LegalText.tsx + legalText.ts Windows'ta aynı modüle çözülür.
clash=$(git -c core.quotepath=off ls-files | awk '
  function add(name, k) { if (name in seen) return; seen[name] = 1; k = tolower(name); n[k]++; names[k] = names[k] "\n  " name }
  {
    count = split($0, part, "/"); path = ""
    for (i = 1; i <= count; i++) { path = path (i > 1 ? "/" : "") part[i]; add(path) }
    if ($0 ~ /\.(ts|tsx|js|jsx|mjs|cjs|mts|cts)$/) { stem = $0; sub(/\.[^.\/]*$/, "", stem); add(stem " (uzantısız)") }
  }
  END { for (k in n) if (n[k] > 1) print names[k] }')
if [ -n "$clash" ]; then
  echo "HATA: Yalnızca harf büyüklüğüyle ayrılan adlar var (Windows'ta çakışır):$clash"; exit 1
fi
echo "OK: yalnızca harf büyüklüğüyle ayrılan ad yok."
