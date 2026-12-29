import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import {
  localDateToExclusiveToUtcIso,
  localDateToFromUtcIso,
} from '../../../core/utils/transaction-query.utils';
import { WalletTransactionsComponent } from './wallet-transactions.component';

describe('WalletTransactionsComponent', () => {
  let httpMock: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [WalletTransactionsComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();

    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('loads and displays deposits, withdrawals, and incoming/outgoing transfers', async () => {
    const fixture = TestBed.createComponent(WalletTransactionsComponent);
    fixture.detectChanges();

    const req = httpMock.expectOne(
      (r) => r.url === '/api/wallet/transactions' && r.params.get('page') === '1',
    );
    expect(req.request.method).toBe('GET');

    req.flush({
      items: [
        {
          id: 1,
          type: 'Deposit',
          direction: 'Credit',
          amount: 1500,
          balanceAfter: 1500,
          counterpartyName: null,
          counterpartyEmail: null,
          createdAt: '2026-12-28T10:00:00Z',
        },
        {
          id: 2,
          type: 'Withdrawal',
          direction: 'Debit',
          amount: 200,
          balanceAfter: 1300,
          counterpartyName: null,
          counterpartyEmail: null,
          createdAt: '2026-12-28T11:00:00Z',
        },
        {
          id: 3,
          type: 'Transfer',
          direction: 'Credit',
          amount: 300,
          balanceAfter: 1600,
          counterpartyName: 'Alice',
          counterpartyEmail: 'alice@example.com',
          createdAt: '2026-12-28T12:00:00Z',
        },
        {
          id: 4,
          type: 'Transfer',
          direction: 'Debit',
          amount: 100,
          balanceAfter: 1500,
          counterpartyName: 'Bob',
          counterpartyEmail: 'bob@example.com',
          createdAt: '2026-12-28T13:00:00Z',
        },
      ],
      totalCount: 4,
      page: 1,
      pageSize: 20,
    });

    fixture.detectChanges();
    await fixture.whenStable();

    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Deposit');
    expect(text).toContain('Withdrawal');
    expect(text).toContain('Incoming (Credit)');
    expect(text).toContain('Outgoing (Debit)');
    expect(text).toContain('Alice');
    expect(text).toContain('alice@example.com');
    expect(text).toContain('Bob');
    expect(text).toContain('bob@example.com');
    expect(text).toContain('Total: 4 transactions');
    expect(text).toContain('Page 1 of 1');

    const rows = (fixture.nativeElement as HTMLElement).querySelectorAll('tbody tr');
    expect(rows.length).toBe(4);
    expect(rows[0].children[3].textContent?.trim()).toBe('—');
    expect(rows[1].children[3].textContent?.trim()).toBe('—');
    expect(rows[0].children[4].textContent?.trim()).toBe('+ ₹1,500.00');
    expect(rows[1].children[4].textContent?.trim()).toBe('− ₹200.00');
    expect(rows[2].children[4].textContent?.trim()).toBe('+ ₹300.00');
    expect(rows[3].children[4].textContent?.trim()).toBe('− ₹100.00');
  });

  it('filters by transaction type and local date range converted to UTC', () => {
    const fixture = TestBed.createComponent(WalletTransactionsComponent);
    fixture.detectChanges();

    httpMock
      .expectOne((r) => r.url === '/api/wallet/transactions')
      .flush({ items: [], totalCount: 0, page: 1, pageSize: 20 });

    const component = fixture.componentInstance;
    component['filterForm'].setValue({
      type: 'Transfer',
      from: '2026-12-01',
      to: '2026-12-10',
    });
    component.applyFilters();

    const filteredReq = httpMock.expectOne((r) => r.url === '/api/wallet/transactions');
    expect(filteredReq.request.params.get('type')).toBe('Transfer');
    expect(filteredReq.request.params.get('from')).toBe(localDateToFromUtcIso('2026-12-01'));
    expect(filteredReq.request.params.get('to')).toBe(localDateToExclusiveToUtcIso('2026-12-10'));
    expect(filteredReq.request.params.get('page')).toBe('1');
    filteredReq.flush({ items: [], totalCount: 0, page: 1, pageSize: 20 });
  });

  it('supports pagination and reset filters', () => {
    const fixture = TestBed.createComponent(WalletTransactionsComponent);
    fixture.detectChanges();

    httpMock
      .expectOne((r) => r.url === '/api/wallet/transactions')
      .flush({
        items: [
          {
            id: 1,
            type: 'Deposit',
            direction: 'Credit',
            amount: 100,
            balanceAfter: 100,
            counterpartyName: null,
            counterpartyEmail: null,
            createdAt: '2026-12-28T10:00:00Z',
          },
        ],
        totalCount: 25,
        page: 1,
        pageSize: 20,
      });

    fixture.detectChanges();
    const component = fixture.componentInstance;
    component.goToPage(2);

    const page2Req = httpMock.expectOne((r) => r.url === '/api/wallet/transactions');
    expect(page2Req.request.params.get('page')).toBe('2');
    page2Req.flush({ items: [], totalCount: 25, page: 2, pageSize: 20 });

    component['filterForm'].patchValue({ type: 'Deposit' });
    component.resetFilters();

    const resetReq = httpMock.expectOne((r) => r.url === '/api/wallet/transactions');
    expect(resetReq.request.params.get('type')).toBeNull();
    expect(resetReq.request.params.get('page')).toBe('1');
    resetReq.flush({ items: [], totalCount: 0, page: 1, pageSize: 20 });
  });

  it('shows empty and error states', async () => {
    const fixture = TestBed.createComponent(WalletTransactionsComponent);
    fixture.detectChanges();

    httpMock
      .expectOne((r) => r.url === '/api/wallet/transactions')
      .flush({ items: [], totalCount: 0, page: 1, pageSize: 20 });

    fixture.detectChanges();
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('No transactions found.');

    fixture.componentInstance.applyFilters();
    httpMock
      .expectOne((r) => r.url === '/api/wallet/transactions')
      .flush(
        { title: 'Server error', detail: 'Failed to load history.' },
        { status: 500, statusText: 'Server Error' },
      );

    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Failed to load history.');
  });
});
