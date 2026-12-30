import { Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { ErrorService } from './Services/error.service';
import { ToastContainer } from './Shared/Components/toast-container/toast-container.component';

@Component({
  imports: [RouterOutlet, ToastContainer],
  selector: 'app-root',
  styleUrl: './app.css',
  templateUrl: './app.html',
})
export class App {
  /** F30: global API error surface; the shell also keeps the Stage 2 toast container. */
  readonly errors = inject(ErrorService);
}
