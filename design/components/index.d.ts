import type * as React from 'react';

/** Status-Tonalität, überall gleich: Information = accent. */
export type Tone = 'neutral' | 'information' | 'positive' | 'warning' | 'negative';

export interface ShellBarProps {
  /** Produktname, Standard "TW-ERP". */
  product?: string;
  /** Mandantennummer, z. B. "100" oder "900". */
  tenant?: string;
  /** Demomandant: zeigt das Kennzeichen DEMO. */
  demo?: boolean;
  /** Kürzel des Benutzers im Avatar, z. B. "TW". */
  user?: string;
  userName?: string;
  searchPlaceholder?: string;
  /** Wird mit dem eingegebenen Transaktionscode aufgerufen (Enter). */
  onTcode?: (code: string) => void;
  /** Zusätzliche Symbole rechts, vor dem Avatar. */
  children?: React.ReactNode;
}
export declare function ShellBar(props: ShellBarProps): React.ReactElement;

export interface ButtonProps extends React.ButtonHTMLAttributes<HTMLButtonElement> {
  /** emphasized: höchstens einmal je Bereich, für die Hauptaktion. */
  variant?: 'default' | 'emphasized' | 'transparent' | 'negative' | 'positive';
  /** compact (Standard, 28px) oder cozy (36px, Tablet). */
  size?: 'compact' | 'cozy';
  /** Angezeigtes Tastenkürzel, z. B. "Strg+S" oder "F8". */
  shortcut?: string;
}
export declare function Button(props: ButtonProps): React.ReactElement;

export interface FieldProps extends React.InputHTMLAttributes<HTMLInputElement> {
  label: string;
  required?: boolean;
  /** Einheit rechts im Feld: "mm", "Stk", "€/h", "min". */
  unit?: string;
  state?: 'none' | 'error' | 'warning';
  /** Hilfe- oder Fehlertext unter dem Feld. */
  message?: string;
  /** end für Zahlen (rechtsbündig). */
  align?: 'start' | 'end';
}
export declare function Field(props: FieldProps): React.ReactElement;

export interface StatusBadgeProps {
  tone?: Tone;
  /** Gefüllt statt hell; nur für den wichtigsten Status einer Seite. */
  inverted?: boolean;
  children: React.ReactNode;
}
export declare function StatusBadge(props: StatusBadgeProps): React.ReactElement;

export interface MessageStripProps {
  tone?: Exclude<Tone, 'neutral'>;
  title?: string;
  closable?: boolean;
  onClose?: () => void;
  children?: React.ReactNode;
}
export declare function MessageStrip(props: MessageStripProps): React.ReactElement | null;

export interface TabItem { id: string; label: string; count?: number }
export interface TabsProps {
  items: TabItem[];
  selected?: string;
  defaultSelected?: string;
  onSelect?: (id: string) => void;
  label?: string;
}
export declare function Tabs(props: TabsProps): React.ReactElement;

export interface ObjectFigure { label: string; value: number | string; unit?: string; digits?: number; emphasis?: boolean }
export interface ObjectHeaderProps {
  title: string;
  subtitle?: string;
  /** Belegnummer, z. B. "AN-2026-0418". */
  objectId?: string;
  status?: { tone: Tone; label: string };
  figures?: ObjectFigure[];
  actions?: React.ReactNode;
}
export declare function ObjectHeader(props: ObjectHeaderProps): React.ReactElement;

export interface DataColumn<Row = Record<string, unknown>> {
  key: string;
  label: string;
  /** end für Zahlen und Beträge. */
  align?: 'start' | 'end';
  width?: string | number;
  digits?: number;
  /** Währungszeichen: formatiert als Betrag. */
  currency?: string;
  render?: (value: unknown, row: Row) => React.ReactNode;
}
export interface DataTableProps<Row = Record<string, unknown>> {
  columns: DataColumn<Row>[];
  rows: Row[];
  /** Summenzeile am Ende (tfoot). */
  sumRow?: Partial<Row>;
  zebra?: boolean;
  selected?: number;
  defaultSelected?: number;
  onSelect?: (index: number, row: Row) => void;
  label?: string;
}
export declare function DataTable(props: DataTableProps): React.ReactElement;

export interface CalcRow {
  /** Zeilennummer im Schema, z. B. "10". */
  key?: string;
  label: string;
  /** Rechenweg in einer Zeile, z. B. "45,00 € je Los / 50 Stk". */
  note?: string;
  /** Zuschlagsbasis in Währung. */
  base?: number | string;
  /** Zuschlagssatz in Prozent. */
  rate?: number | string;
  value: number;
  kind?: 'line' | 'subtotal' | 'total';
}
export interface CalcSchemaProps { rows: CalcRow[]; currency?: string; label?: string }
export declare function CalcSchema(props: CalcSchemaProps): React.ReactElement;

export interface TileProps {
  title: string;
  subtitle?: string;
  value?: number | string;
  unit?: string;
  digits?: number;
  footer?: string;
  /** Transaktionscode der Anwendung, z. B. "KA01". */
  tcode?: string;
  onClick?: () => void;
}
export declare function Tile(props: TileProps): React.ReactElement;

export interface TouchActionProps extends React.ButtonHTMLAttributes<HTMLButtonElement> {
  tone?: Tone;
  /** Aktueller Status des Arbeitsplatzes. */
  pressed?: boolean;
}
export declare function TouchAction(props: TouchActionProps): React.ReactElement;

/** Deutsche Zahl: 1.234,56 */
export declare function formatNumber(value: number, digits?: number): string;
/** Deutscher Betrag: 1.234,56 € (geschütztes Leerzeichen). */
export declare function formatCurrency(value: number, currency?: string): string;

declare global {
  interface Window {
    TwErp: {
      ShellBar: typeof ShellBar; Button: typeof Button; Field: typeof Field; StatusBadge: typeof StatusBadge;
      MessageStrip: typeof MessageStrip; Tabs: typeof Tabs; ObjectHeader: typeof ObjectHeader; DataTable: typeof DataTable;
      CalcSchema: typeof CalcSchema; Tile: typeof Tile; TouchAction: typeof TouchAction;
      formatNumber: typeof formatNumber; formatCurrency: typeof formatCurrency;
    };
  }
}
