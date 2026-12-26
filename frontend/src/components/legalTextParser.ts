/**
 * KVKK metinleri için küçük, güvenli biçim (HTML yok): "## " başlık, "- " madde, boş satır paragraf.
 * Ardışık düz satırlar aynı paragrafta satır sonuyla korunur (adres blokları gibi). Vitest: legalTextParser.test.ts.
 */
export type LegalBlock =
  | { type: 'heading'; text: string }
  | { type: 'paragraph'; lines: string[] }
  | { type: 'list'; items: string[] }

export function parseLegal(text: string): LegalBlock[] {
  const blocks: LegalBlock[] = []
  let para: string[] = []
  let list: string[] = []
  const flush = () => {
    if (para.length) blocks.push({ type: 'paragraph', lines: para })
    if (list.length) blocks.push({ type: 'list', items: list })
    para = []
    list = []
  }
  for (const raw of text.replace(/\r\n?/g, '\n').split('\n')) {
    const line = raw.trim()
    if (!line) { flush(); continue }
    if (line.startsWith('## ')) { flush(); blocks.push({ type: 'heading', text: line.slice(3).trim() }); continue }
    if (/^[-•]\s+/.test(line)) {
      if (para.length) { blocks.push({ type: 'paragraph', lines: para }); para = [] }
      list.push(line.replace(/^[-•]\s+/, ''))
      continue
    }
    if (list.length) { blocks.push({ type: 'list', items: list }); list = [] }
    para.push(line)
  }
  flush()
  return blocks
}
