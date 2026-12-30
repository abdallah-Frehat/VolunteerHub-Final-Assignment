import { Component, inject } from '@angular/core';
import { ToastService } from '../../../Core/Services/toast.service';
import { ToastComponent } from '../toast/toast.component';

/** Registered in App (F23), mirroring the LMS ToastContainer architecture. */
@Component({
  selector: 'app-toast-container',
  imports: [ToastComponent],
  templateUrl: './toast-container.html',
  styleUrl: './toast-container.css',
})
export class ToastContainer {
  readonly toastService = inject(ToastService);
}
