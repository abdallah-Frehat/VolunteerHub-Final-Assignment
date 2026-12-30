import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';

/** Wildcard fallback page (F12). */
@Component({
  selector: 'app-not-found',
  imports: [RouterLink],
  templateUrl: './not-found.html',
  styleUrl: './not-found.css',
})
export class NotFoundComponent {}
