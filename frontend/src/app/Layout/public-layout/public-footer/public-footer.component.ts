import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';

/** Public footer (F11), following the approved template visual layout. */
@Component({
  selector: 'app-public-footer',
  imports: [RouterLink],
  templateUrl: './public-footer.html',
  styleUrl: './public-footer.css',
})
export class PublicFooterComponent {}
