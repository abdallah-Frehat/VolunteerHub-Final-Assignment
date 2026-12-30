import { Component, inject } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { BreadcrumbsComponent } from '../../Shared/Components/breadcrumbs/breadcrumbs.component';
import { SessionService } from '../../Services/session.service';

/** F31: safe destination for wrong-role visits; never grants access. */
@Component({
  selector: 'app-access-denied',
  imports: [RouterLink, BreadcrumbsComponent],
  templateUrl: './access-denied.html',
  styleUrl: './access-denied.css',
})
export class AccessDeniedComponent {
  private readonly route = inject(ActivatedRoute);
  readonly session = inject(SessionService);
  readonly required = this.route.snapshot.queryParamMap.get('required') ?? '';
}
