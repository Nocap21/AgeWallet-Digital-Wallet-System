import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import {
  localDateToExclusiveToUtcIso,
  localDateToFromUtcIso,
} from '../../core/utils/transaction-query.utils';
import { AdminTransactionsComponent } from './admin-transactions.component';

describe('AdminTransactionsComponent', () => {
  let httpMock: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [AdminTransactionsComponent],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();

    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('loads and displays admin transactions with sender and recipient info', async () => {
    const fixture = TestBed.createComponent(AdminTransactionsComponent);
    fixture.detectChanges();

    const req = httpMock.expectOne(
      (r) => r.url === '/api/admin/transactions' && r.params.get('page') === '1',
    );
    req.flush({
      items: [
        {
          id: 101,
          type: 'Transfer',
          amount: 250,
          fromWalletId: 10,
          fromUserName: 'Alice',
          fromUserEmail: 'alice@example.com',
          toWalletId: 11,
          toUserName: 'Bob',
          toUserEmail: 'bob@example.com',
          createdAt: '2026-12-28T14:00:00Z',
        },
        {
          id: 102,
          type: 'Deposit',
          amount: 1000,
          fromWalletId: null,
          fromUserName: null,
          fromUserEmail: null,
          toWalletId: 10,
          toUserName: 'Alice',
          toUserEmail: 'alice@example.com',
          createdAt: '2026-12-28T12:00:00Z',
        },
        {
          id: 103,
          type: 'Withdrawal',
          amount: 200,
          fromWalletId: 10,
          fromUserName: 'Alice',
          fromUserEmail: 'alice@example.com',
          toWalletId: null,
          toUserName: null,
          toUserEmail: null,
          createdAt: '2026-12-28T11:00:00Z',
        },
      ],
      totalCount: 3,
      page: 1,
      pageSize: 20,
    });

    fixture.detectChanges();
    await fixture.whenStable();

    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('#101');
    expect(text).toContain('Alice');
    expect(text).toContain('alice@example.com');
    expect(text).toContain('Bob');
    expect(text).toContain('bob@example.com');
    expect(text).toContain('Total: 3 transactions');

    const rows = (fixture.nativeElement as HTMLElement).querySelectorAll('tbody tr');
    expect(rows.length).toBe(3);
    const transferAmountText = rows[0].children[5].textContent?.replace(/\s+/g, ' ').trim();
    expect(transferAmountText).toContain('Sender: − ₹250.00');
    expect(transferAmountText).toContain('Recipient: + ₹250.00');
    expect(rows[1].children[5].textContent?.trim()).toBe('+ ₹1,000.00');
    expect(rows[2].children[5].textContent?.trim()).toBe('− ₹200.00');
  });

  it('applies type and date-range filters', () => {
    const fixture = TestBed.createComponent(AdminTransactionsComponent);
    fixture.detectChanges();

    httpMock
      .expectOne((r) => r.url === '/api/admin/transactions')
      .flush({ items: [], totalCount: 0, page: 1, pageSize: 20 });

    const component = fixture.componentInstance;
    component['filterForm'].setValue({
      type: 'Deposit',
      from: '2026-12-05',
      to: '2026-12-06',
    });
    component.applyFilters();

    const req = httpMock.expectOne((r) => r.url === '/api/admin/transactions');
    expect(req.request.params.get('type')).toBe('Deposit');
    expect(req.request.params.get('from')).toBe(localDateToFromUtcIso('2026-12-05'));
    expect(req.request.params.get('to')).toBe(localDateToExclusiveToUtcIso('2026-12-06'));
    req.flush({ items: [], totalCount: 0, page: 1, pageSize: 20 });
  });

  it('shows empty and error states', async () => {
    const fixture = TestBed.createComponent(AdminTransactionsComponent);
    fixture.detectChanges();

    httpMock
      .expectOne((r) => r.url === '/api/admin/transactions')
      .flush({ items: [], totalCount: 0, page: 1, pageSize: 20 });

    fixture.detectChanges();
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('No transactions found.');

    fixture.componentInstance.applyFilters();
    httpMock
      .expectOne((r) => r.url === '/api/admin/transactions')
      .flush(
        { title: 'Forbidden', detail: 'Admin access required.' },
        { status: 403, statusText: 'Forbidden' },
      );

    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Admin access required.');
  });
});
