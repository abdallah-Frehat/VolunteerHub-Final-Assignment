import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';

/** F36: shown for a malformed id or a record the API does not return. */
@Component({
  selector: 'app-event-not-found',
  imports: [RouterLink],
  template: `
    <div class="empty-panel panel">
      <h1 class="h2">Event not found</h1>
      <p>This event does not exist or is no longer available.</p>
      <a class="btn btn-primary" routerLink="/events">Browse events</a>
    </div>
  `,
})
export class EventNotFoundComponent {}
