import { Component, computed, inject } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { findApiGap } from '../../../Core/api-gaps';

/** F34: honest blocker state rendered from the verified API-gap register. */
@Component({
  selector: 'app-api-gap-notice',
  imports: [RouterLink],
  templateUrl: './api-gap-notice.html',
  styleUrl: './api-gap-notice.css',
})
export class ApiGapNoticeComponent {
  private readonly route = inject(ActivatedRoute);
  readonly gap = computed(() => findApiGap(String(this.route.snapshot.data['gap'] ?? '')));
}
