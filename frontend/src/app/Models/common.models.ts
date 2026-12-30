/** Shared backend DTO shapes verified against VolunteerHub.Core/DTOs.
 *  Property names are camelCase because ASP.NET Core serializes records with camelCase JSON. */

export interface PageResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
}

export interface PagedResultDto<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

/** ErrorResponseDto(StatusCode, Title, Message) from ExceptionHandlingMiddleware. */
export interface ErrorResponseDto {
  statusCode: number;
  title: string;
  message: string;
}

export type QueryValue = string | number | boolean | null | undefined;
export type QueryRecord = Record<string, QueryValue>;
