// Prinzipskizze je Elementtyp: Werkstück grau, abgetragener Bereich in der Akzentfarbe, Maße mit Feldnamen.
// Das Maß des Feldes mit dem Fokus ist hervorgehoben. Farben nur über CSS-Klassen (Tokens), keine festen Werte.
import type { ReactNode } from 'react'

type Mass = { name: string; text: string; x1: number; y1: number; x2: number; y2: number; tx: number; ty: number }

function Masslinie({ m, aktiv }: { m: Mass; aktiv: boolean }) {
  return (
    <g className={aktiv ? 'tw-sk-dim tw-sk-dim-active' : 'tw-sk-dim'}>
      <line x1={m.x1} y1={m.y1} x2={m.x2} y2={m.y2} markerStart="url(#tw-sk-pfeil)" markerEnd="url(#tw-sk-pfeil)" />
      <text x={m.tx} y={m.ty} textAnchor="middle">{m.text}</text>
    </g>
  )
}

const WELLE = 'M20 30 H200 V90 H20 Z'

const PLATTE = <rect className="tw-sk-part" x={20} y={30} width={180} height={70} />

/** ohneAchse: prismatisches Werkstück ohne Drehachse (Fräsen). */
function Inhalt(typ: string): { form: ReactNode; masse: Mass[]; ohneAchse?: boolean } | null {
  switch (typ) {
    case 'plandrehen':
      return {
        form: <><path className="tw-sk-part" d="M20 30 H190 V90 H20 Z" /><rect className="tw-sk-cut" x={190} y={30} width={14} height={60} /></>,
        masse: [
          { name: 'aufmass', text: 'Planaufmaß', x1: 190, y1: 100, x2: 204, y2: 100, tx: 197, ty: 114 },
          { name: 'dAussen', text: 'Ø außen', x1: 214, y1: 30, x2: 214, y2: 90, tx: 226, ty: 64 },
        ],
      }
    case 'laengsdrehen':
      return {
        form: <><path className="tw-sk-part" d="M20 30 H110 V45 H200 V75 H110 V90 H20 Z" /><path className="tw-sk-cut" d="M110 30 H200 V45 H110 Z M110 75 H200 V90 H110 Z" /></>,
        masse: [
          { name: 'laenge', text: 'Länge', x1: 110, y1: 104, x2: 200, y2: 104, tx: 155, ty: 116 },
          { name: 'dVon', text: 'Ø von', x1: 12, y1: 30, x2: 12, y2: 90, tx: 12, ty: 22 },
          { name: 'dBis', text: 'Ø bis', x1: 212, y1: 45, x2: 212, y2: 75, tx: 226, ty: 64 },
        ],
      }
    case 'ausdrehen':
      return {
        form: <><path className="tw-sk-part" d="M20 30 H200 V45 H120 V75 H200 V90 H20 Z" /><path className="tw-sk-cut" d="M120 45 H200 V52 H120 Z M120 68 H200 V75 H120 Z" /></>,
        masse: [
          { name: 'laenge', text: 'Länge', x1: 120, y1: 104, x2: 200, y2: 104, tx: 160, ty: 116 },
          { name: 'dBis', text: 'Ø fertig', x1: 208, y1: 45, x2: 208, y2: 75, tx: 208, ty: 40 },
          { name: 'dVon', text: 'Ø vor', x1: 224, y1: 52, x2: 224, y2: 68, tx: 226, ty: 82 },
        ],
      }
    case 'kegel':
      return {
        form: <><path className="tw-sk-part" d="M20 30 H110 L200 45 V75 L110 90 H20 Z" /><path className="tw-sk-cut" d="M110 30 H200 V45 Z M110 90 H200 V75 Z" /></>,
        masse: [
          { name: 'laenge', text: 'Länge', x1: 110, y1: 104, x2: 200, y2: 104, tx: 155, ty: 116 },
          { name: 'dGross', text: 'Ø groß', x1: 12, y1: 30, x2: 12, y2: 90, tx: 12, ty: 22 },
          { name: 'dKlein', text: 'Ø klein', x1: 212, y1: 45, x2: 212, y2: 75, tx: 226, ty: 64 },
        ],
      }
    case 'einstich':
      return {
        form: <><path className="tw-sk-part" d="M20 30 H100 V40 H130 V30 H200 V90 H130 V80 H100 V90 H20 Z" /><path className="tw-sk-cut" d="M100 30 H130 V40 H100 Z M100 80 H130 V90 H100 Z" /></>,
        masse: [
          { name: 'breite', text: 'Breite', x1: 100, y1: 18, x2: 130, y2: 18, tx: 115, ty: 12 },
          { name: 'tiefe', text: 'Tiefe', x1: 140, y1: 80, x2: 140, y2: 90, tx: 162, ty: 104 },
          { name: 'd', text: 'Ø', x1: 212, y1: 30, x2: 212, y2: 90, tx: 222, ty: 64 },
        ],
      }
    case 'fase':
      return {
        form: <><path className="tw-sk-part" d="M20 30 H188 L200 42 V78 L188 90 H20 Z" /><path className="tw-sk-cut" d="M188 30 H200 V42 Z M188 90 H200 V78 Z" /></>,
        masse: [
          { name: 'breite', text: 'Fase', x1: 188, y1: 18, x2: 200, y2: 18, tx: 194, ty: 12 },
          { name: 'd', text: 'Ø', x1: 212, y1: 30, x2: 212, y2: 90, tx: 222, ty: 64 },
        ],
      }
    case 'gewindedrehen':
      return {
        form: (
          <>
            <path className="tw-sk-part" d={WELLE} />
            <path className="tw-sk-cut" d="M120 30 l8 8 l8 -8 l8 8 l8 -8 l8 8 l8 -8 l8 8 l8 -8 l8 8 V30 Z M120 90 l8 -8 l8 8 l8 -8 l8 8 l8 -8 l8 8 l8 -8 l8 8 l8 -8 V90 Z" />
          </>
        ),
        masse: [
          { name: 'laenge', text: 'Gewindelänge', x1: 120, y1: 104, x2: 200, y2: 104, tx: 160, ty: 116 },
          { name: 'steigung', text: 'P', x1: 120, y1: 18, x2: 136, y2: 18, tx: 128, ty: 12 },
          { name: 'd', text: 'Ø', x1: 212, y1: 30, x2: 212, y2: 90, tx: 222, ty: 64 },
        ],
      }
    case 'bohren-zentrisch':
      return {
        form: <><path className="tw-sk-part" d={WELLE} /><rect className="tw-sk-cut" x={130} y={52} width={70} height={16} /></>,
        masse: [
          { name: 'tiefe', text: 'Tiefe', x1: 130, y1: 104, x2: 200, y2: 104, tx: 165, ty: 116 },
          { name: 'd', text: 'Ø', x1: 212, y1: 52, x2: 212, y2: 68, tx: 222, ty: 64 },
        ],
      }
    case 'abstechen':
      return {
        form: <><path className="tw-sk-part" d={WELLE} /><rect className="tw-sk-cut" x={150} y={30} width={10} height={60} /></>,
        masse: [
          { name: 'stechbreite', text: 'Stechbreite', x1: 150, y1: 18, x2: 160, y2: 18, tx: 155, ty: 12 },
          { name: 'd', text: 'Ø', x1: 212, y1: 30, x2: 212, y2: 90, tx: 222, ty: 64 },
        ],
      }
    case 'bohren':
    case 'senken':
    case 'reiben':
    case 'gewindebohren':
    case 'gewindeformen':
      return {
        form: (
          <>
            <rect className="tw-sk-part" x={30} y={30} width={180} height={70} />
            <rect className="tw-sk-cut" x={105} y={30} width={30} height={typ === 'senken' ? 10 : 50} />
            {typ === 'gewindebohren' || typ === 'gewindeformen' ? <path className="tw-sk-thread" d="M105 40 H135 M105 50 H135 M105 60 H135 M105 70 H135" /> : null}
          </>
        ),
        masse: [
          { name: 'd', text: 'Ø', x1: 105, y1: 18, x2: 135, y2: 18, tx: 120, ty: 12 },
          { name: 'tiefe', text: 'Tiefe', x1: 145, y1: 30, x2: 145, y2: typ === 'senken' ? 40 : 80, tx: 168, ty: 60 },
        ],
      }
    // Fräsen: Ansicht von der Seite (Planen, Schulter, Nut, Fase) bzw. von oben (Kontur, Taschen).
    case 'planfraesen':
      return {
        ohneAchse: true,
        form: <><rect className="tw-sk-part" x={20} y={42} width={180} height={52} /><rect className="tw-sk-cut" x={20} y={30} width={180} height={12} /></>,
        masse: [
          { name: 'laenge', text: 'Länge', x1: 20, y1: 104, x2: 200, y2: 104, tx: 110, ty: 116 },
          { name: 'aufmass', text: 'Abtrag', x1: 210, y1: 30, x2: 210, y2: 42, tx: 218, ty: 58 },
        ],
      }
    case 'schulterfraesen':
      return {
        ohneAchse: true,
        form: <><path className="tw-sk-part" d="M20 30 H140 V65 H200 V95 H20 Z" /><rect className="tw-sk-cut" x={140} y={30} width={60} height={35} /></>,
        masse: [
          { name: 'breite', text: 'Breite', x1: 140, y1: 18, x2: 200, y2: 18, tx: 170, ty: 12 },
          { name: 'tiefe', text: 'Tiefe', x1: 208, y1: 30, x2: 208, y2: 65, tx: 220, ty: 82 },
        ],
      }
    case 'konturfraesen':
      return {
        ohneAchse: true,
        form: <><rect className="tw-sk-cut" x={30} y={22} width={170} height={76} /><rect className="tw-sk-part" x={42} y={34} width={146} height={52} rx={8} /></>,
        masse: [
          { name: 'aufmass', text: 'Aufmaß', x1: 188, y1: 60, x2: 200, y2: 60, tx: 196, ty: 14 },
          { name: 'laenge', text: 'Konturlänge', x1: 50, y1: 78, x2: 180, y2: 78, tx: 115, ty: 72 },
        ],
      }
    case 'tasche':
      return {
        ohneAchse: true,
        form: <>{PLATTE}<rect className="tw-sk-cut" x={55} y={45} width={110} height={40} rx={8} /></>,
        masse: [
          { name: 'laenge', text: 'Länge', x1: 55, y1: 18, x2: 165, y2: 18, tx: 110, ty: 12 },
          { name: 'breite', text: 'Breite', x1: 208, y1: 45, x2: 208, y2: 85, tx: 220, ty: 98 },
        ],
      }
    case 'kreistasche':
      return {
        ohneAchse: true,
        form: <>{PLATTE}<circle className="tw-sk-cut" cx={110} cy={65} r={26} /></>,
        masse: [{ name: 'd', text: 'Ø', x1: 84, y1: 18, x2: 136, y2: 18, tx: 110, ty: 12 }],
      }
    case 'nutfraesen':
      return {
        ohneAchse: true,
        form: <><path className="tw-sk-part" d="M20 30 H90 V65 H130 V30 H200 V95 H20 Z" /><rect className="tw-sk-cut" x={90} y={30} width={40} height={35} /></>,
        masse: [
          { name: 'breite', text: 'Breite', x1: 90, y1: 18, x2: 130, y2: 18, tx: 110, ty: 12 },
          { name: 'tiefe', text: 'Tiefe', x1: 140, y1: 30, x2: 140, y2: 65, tx: 162, ty: 52 },
        ],
      }
    case 'kantenfase':
      return {
        ohneAchse: true,
        form: <><path className="tw-sk-part" d="M32 30 H188 L200 42 V95 H20 V42 Z" /><path className="tw-sk-cut" d="M188 30 H200 V42 Z M32 30 H20 V42 Z" /></>,
        masse: [{ name: 'breite', text: 'Fase', x1: 188, y1: 18, x2: 200, y2: 18, tx: 194, ty: 12 }],
      }
    default:
      return null
  }
}

/** Skizze zum Elementtyp; null, wenn der Typ keine hat (Planzeitbaustein). */
export function Elementskizze({ typ, aktiv }: { typ: string; aktiv: string | null }) {
  const inhalt = Inhalt(typ)
  if (!inhalt) return null
  return (
    <svg className="tw-sketch" viewBox="0 0 240 120" role="img" aria-label="Prinzipskizze mit Maßen">
      <defs>
        <marker id="tw-sk-pfeil" viewBox="0 0 6 6" refX="3" refY="3" markerWidth="6" markerHeight="6" orient="auto-start-reverse">
          <path className="tw-sk-arrow" d="M0 0 L6 3 L0 6 Z" />
        </marker>
      </defs>
      {inhalt.ohneAchse ? null : <line className="tw-sk-axis" x1={10} y1={60} x2={232} y2={60} />}
      {inhalt.form}
      {inhalt.masse.map((m) => <Masslinie key={m.name} m={m} aktiv={aktiv === m.name} />)}
    </svg>
  )
}
