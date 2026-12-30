import { DatePipe } from '@angular/common';
import { Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { EventResponseDto } from '../../../Models';
import { BadgeComponent } from '../badge/badge.component';
import { CoverImageComponent } from '../cover-image/cover-image.component';

/**
 * Presentational event card (F15, F21) showing a real EventResponseDto (F35, F37).
 * Places left are not shown: GET /api/events does not load shifts, only GET /api/events/{id} does.
 */
@Component({
  selector: 'app-event-card',
  imports: [DatePipe, RouterLink, BadgeComponent, CoverImageComponent],
  templateUrl: './event-card.html',
  styleUrl: './event-card.css',
})
export class EventCardComponent {
  readonly event = input.required<EventResponseDto>();
}
