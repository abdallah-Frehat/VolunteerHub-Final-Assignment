import { Component, computed, input } from '@angular/core';

/** F37: placeholder cards or rows shown while a request is pending. */
@Component({
  selector: 'app-skeleton-list',
  templateUrl: './skeleton-list.html',
  styleUrl: './skeleton-list.css',
})
export class SkeletonListComponent {
  readonly count = input(3);
  readonly layout = input<'cards' | 'rows'>('cards');
  readonly label = input('Loading…');
  readonly items = computed(() => Array.from({ length: this.count() }, (_, index) => index));
}
