import { Injectable, signal } from '@angular/core';
export interface Notice { id: number; text: string; kind: 'success' | 'error' }
@Injectable({ providedIn: 'root' })
export class Notices {
  readonly items = signal<Notice[]>([]);
  private id = 0;
  show(text: string, kind: Notice['kind'] = 'success') { this.items.update(items => [...items.slice(-3), { id: ++this.id, text, kind }]); }
  dismiss(id: number) { this.items.update(items => items.filter(item => item.id !== id)); }
}
