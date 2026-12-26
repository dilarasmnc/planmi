import { parseLegal } from './legalTextParser'
import './legal-text.css'

/** KVKK metnini başlık/paragraf/madde olarak çizer. Metin düz metin olarak işlenir (HTML yorumlanmaz). */
export function LegalText({ text, headingLevel = 3 }: { text: string; headingLevel?: 2 | 3 | 4 }) {
  const H = `h${headingLevel}` as const
  return (
    <div className="legal-text">
      {parseLegal(text).map((b, i) => {
        if (b.type === 'heading') return <H key={i}>{b.text}</H>
        if (b.type === 'list') return <ul key={i}>{b.items.map((it, j) => <li key={j}>{it}</li>)}</ul>
        return <p key={i}>{b.lines.map((l, j) => <span key={j}>{j > 0 && <br />}{l}</span>)}</p>
      })}
    </div>
  )
}
