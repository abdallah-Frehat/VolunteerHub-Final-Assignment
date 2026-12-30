import { DatePipe } from '@angular/common';
import { Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SHIFT_UNAVAILABLE_REASON, ShiftAvailability, isCancellable } from '../../../Core/shift-eligibility';
import { Role, ShiftResponseDto, ShiftSignupResponseDto } from '../../../Models';
import { BadgeComponent } from '../badge/badge.component';

/** F36 / F39–F42: one shift with backend capacity values and the action its viewer may take. */
@Component({
  selector: 'app-shift-choice',
  imports: [DatePipe, RouterLink, BadgeComponent],
  templateUrl: './shift-choice.html',
  styleUrl: './shift-choice.css',
})
export class ShiftChoiceComponent {
  readonly shift = input.required<ShiftResponseDto>();
  readonly availability = input.required<ShiftAvailability>();
  /** Null for anonymous visitors, who are sent to sign in and back to returnUrl. */
  readonly role = input<Role | null>(null);
  readonly returnUrl = input('/events');
  readonly signup = input<ShiftSignupResponseDto | null>(null);
  /** Whether the Volunteer's own signups are known; a request is offered only when they are. */
  readonly signupsStatus = input<'loading' | 'ready' | 'error'>('ready');
  readonly now = input(Date.now());
  readonly busy = input(false);
  /** Disables the action while another shift's request is in flight. */
  readonly locked = input(false);
  readonly error = input('');
  readonly hint = input('');

  readonly requested = output<void>();
  readonly cancelRequested = output<void>();
  readonly refresh = output<void>();
  readonly recheck = output<void>();

  readonly unavailableReason = computed(() => {
    const value = this.availability();
    return value === 'available' ? '' : SHIFT_UNAVAILABLE_REASON[value];
  });
  readonly cancellable = computed(() => {
    const signup = this.signup();
    return signup !== null && isCancellable(signup.status, this.shift().startTime, this.now());
  });
}
