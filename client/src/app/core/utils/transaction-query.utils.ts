import { HttpParams } from '@angular/common/http';
import { TransactionQueryParams } from '../models/wallet.models';

/**
 * Converts a local YYYY-MM-DD date string to a UTC ISO string at local start of day (00:00:00.000).
 */
export function localDateToFromUtcIso(dateStr: string): string | undefined {
  const parsed = parseLocalDateParts(dateStr);
  if (!parsed) {
    return undefined;
  }
  return new Date(parsed.year, parsed.month - 1, parsed.day).toISOString();
}

/**
 * Converts a local YYYY-MM-DD date string to an exclusive UTC ISO upper bound
 * at the start of the next local day (00:00:00.000).
 */
export function localDateToExclusiveToUtcIso(dateStr: string): string | undefined {
  const parsed = parseLocalDateParts(dateStr);
  if (!parsed) {
    return undefined;
  }
  return new Date(parsed.year, parsed.month - 1, parsed.day + 1).toISOString();
}

export function buildTransactionQueryParams(query: TransactionQueryParams): HttpParams {
  let params = new HttpParams();
  if (query.type) {
    params = params.set('type', query.type);
  }
  if (query.from) {
    params = params.set('from', query.from);
  }
  if (query.to) {
    params = params.set('to', query.to);
  }
  if (query.page !== undefined) {
    params = params.set('page', String(query.page));
  }
  if (query.pageSize !== undefined) {
    params = params.set('pageSize', String(query.pageSize));
  }
  return params;
}

function parseLocalDateParts(
  dateStr: string,
): { year: number; month: number; day: number } | null {
  const trimmed = dateStr.trim();
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(trimmed);
  if (!match) {
    return null;
  }
  return {
    year: Number(match[1]),
    month: Number(match[2]),
    day: Number(match[3]),
  };
}
