import { useEffect, useMemo, useState } from 'react';
import {
  ArrowDownLeft,
  ArrowUpRight,
  Building2,
  ChevronLeft,
  ChevronRight,
  CreditCard,
  PlusCircle,
  Send,
  Wallet,
} from 'lucide-react';
import {
  walletService,
  type WalletTopUpDto,
  type WalletTransactionResponse,
  type WithdrawalRequestDto,
} from '@/services/wallet.service';
import { invalidateTopics, useRealtimeRefresh } from '@/services/realtimeSync';
import { appToast, getApiErrorMessage } from '@/utils/toast';

const PAGE_SIZE = 8;
const QUICK_AMOUNTS = [50_000, 100_000, 200_000, 500_000];

const currencyFormatter = new Intl.NumberFormat('vi-VN', {
  style: 'currency',
  currency: 'VND',
  maximumFractionDigits: 0,
});

const dateFormatter = new Intl.DateTimeFormat('vi-VN', {
  dateStyle: 'medium',
  timeStyle: 'short',
});

function formatCurrency(value: number) {
  return currencyFormatter.format(value);
}

function formatTransactionType(type: WalletTransactionResponse['type']) {
  const labels: Record<string, string> = {
    OrderRefund: 'Hoàn tiền đơn hủy',
    OrderPayment: 'Thanh toán đơn hàng',
    TopUp: 'Nạp tiền vào ví',
    Withdraw: 'Rút tiền về ngân hàng',
    RestaurantPayout: 'Doanh thu nhà hàng',
    ShipperPayout: 'Thu nhập giao hàng',
    CodSettlementDeduction: 'Khấu trừ thu hộ COD',
    CodDebtRepayment: 'Nộp bù công nợ COD',
    WithdrawalRefund: 'Hoàn tiền lệnh rút bị từ chối',
  };

  return labels[type] ?? type;
}

function getTransactionDirection(type: WalletTransactionResponse['type']) {
  return type === 'OrderPayment' || type === 'Withdraw' || type === 'CodSettlementDeduction'
    ? 'out'
    : 'in';
}

function getTransactionAmount(type: WalletTransactionResponse['type'], amount: number) {
  const direction = getTransactionDirection(type);
  return direction === 'out' ? -amount : amount;
}

function getTransactionTone(type: WalletTransactionResponse['type']) {
  return getTransactionDirection(type) === 'in' ? 'text-emerald-600' : 'text-rose-600';
}

const STATUS_BADGE: Record<string, { label: string; cls: string }> = {
  Pending: { label: 'Chờ duyệt', cls: 'bg-amber-50 text-amber-700 border-amber-200' },
  Completed: { label: 'Hoàn tất', cls: 'bg-emerald-50 text-emerald-700 border-emerald-200' },
  Approved: { label: 'Đã chuyển khoản', cls: 'bg-emerald-50 text-emerald-700 border-emerald-200' },
  Rejected: { label: 'Từ chối (Đã hoàn ví)', cls: 'bg-rose-50 text-rose-700 border-rose-200' },
  Cancelled: { label: 'Đã hủy', cls: 'bg-slate-100 text-slate-600 border-slate-200' },
  Failed: { label: 'Thất bại', cls: 'bg-rose-50 text-rose-700 border-rose-200' },
};

export function WalletTab() {
  const [balance, setBalance] = useState(0);
  const [page, setPage] = useState(1);
  const [transactions, setTransactions] = useState<WalletTransactionResponse[]>([]);
  const [topUps, setTopUps] = useState<WalletTopUpDto[]>([]);
  const [withdrawals, setWithdrawals] = useState<WithdrawalRequestDto[]>([]);
  const [totalPages, setTotalPages] = useState(1);
  const [loading, setLoading] = useState(true);
  const [loadingMore, setLoadingMore] = useState(false);
  const [error, setError] = useState('');

  const [activeAction, setActiveAction] = useState<'none' | 'topup' | 'withdraw'>('none');
  const [historyTab, setHistoryTab] = useState<'transactions' | 'topups' | 'withdrawals'>('transactions');

  // Top-up form
  const [topUpAmount, setTopUpAmount] = useState('100000');
  const [topUpMethod, setTopUpMethod] = useState<'VnPay' | 'BankTransfer'>('BankTransfer');
  const [topUpNote, setTopUpNote] = useState('');
  const [submittingTopUp, setSubmittingTopUp] = useState(false);

  // Withdrawal form
  const [withdrawAmount, setWithdrawAmount] = useState('');
  const [bankName, setBankName] = useState('');
  const [bankAccountNumber, setBankAccountNumber] = useState('');
  const [bankAccountHolder, setBankAccountHolder] = useState('');
  const [withdrawNote, setWithdrawNote] = useState('');
  const [submittingWithdraw, setSubmittingWithdraw] = useState(false);

  const loadWallet = async (nextPage: number, silent = false) => {
    try {
      if (!silent) {
        if (nextPage === 1) {
          setLoading(true);
        } else {
          setLoadingMore(true);
        }
      }

      const [balanceResponse, historyResponse, topUpsRes, withdrawalsRes] = await Promise.all([
        walletService.getBalance(),
        walletService.getHistory(nextPage, PAGE_SIZE),
        walletService.getMyTopUps(1, 15).catch(() => null),
        walletService.getMyWithdrawals(1, 15).catch(() => null),
      ]);

      if (!balanceResponse.isSuccess || !historyResponse.isSuccess) {
        throw new Error(balanceResponse.message ?? historyResponse.message ?? 'Không thể tải thông tin ví.');
      }

      setBalance(balanceResponse.data.balance ?? 0);
      setTransactions(historyResponse.data.data ?? []);
      setTotalPages(historyResponse.data.meta?.totalPages ?? 1);
      setPage(historyResponse.data.meta?.page ?? nextPage);
      setTopUps(topUpsRes?.data?.data ?? []);
      setWithdrawals(withdrawalsRes?.data?.data ?? []);
      setError('');
    } catch (requestError) {
      if (!silent) {
        const message = requestError instanceof Error ? requestError.message : 'Không thể tải thông tin ví.';
        setError(message);
      }
    } finally {
      if (!silent) {
        setLoading(false);
        setLoadingMore(false);
      }
    }
  };

  useEffect(() => {
    void loadWallet(1);
  }, []);

  useRealtimeRefresh(['wallet', 'orders'], () => {
    void loadWallet(page, true);
  });

  const summary = useMemo(() => {
    const incoming = transactions
      .filter((t) => getTransactionDirection(t.type) === 'in')
      .reduce((sum, t) => sum + t.amount, 0);

    const outgoing = transactions
      .filter((t) => getTransactionDirection(t.type) === 'out')
      .reduce((sum, t) => sum + t.amount, 0);

    return { incoming, outgoing };
  }, [transactions]);

  const handlePageChange = (nextPage: number) => {
    if (nextPage < 1 || nextPage > totalPages) return;
    void loadWallet(nextPage);
  };

  const handleCreateTopUp = async (e: React.FormEvent) => {
    e.preventDefault();
    const amount = Number(topUpAmount);
    if (!Number.isFinite(amount) || amount < 10_000) {
      appToast.error('Số tiền nạp tối thiểu là 10.000đ.');
      return;
    }

    setSubmittingTopUp(true);
    try {
      const res = await walletService.createTopUp({
        amount,
        method: topUpMethod,
        note: topUpNote.trim() || undefined,
      });
      if (!res.isSuccess || !res.data) {
        appToast.error(res.message || 'Không thể tạo lệnh nạp tiền.');
        return;
      }

      if (res.data.paymentUrl) {
        appToast.info('Đang chuyển hướng tới cổng VNPAY để nạp ví...');
        window.location.href = res.data.paymentUrl;
        return;
      }

      appToast.success(
        `Đã tạo lệnh nạp ${formatCurrency(amount)} (Mã: ${res.data.referenceCode}). Vui lòng chuyển khoản kèm mã này để Admin xác nhận cộng ví.`
      );
      setTopUpNote('');
      setActiveAction('none');
      setHistoryTab('topups');
      invalidateTopics(['wallet', 'admin']);
      await loadWallet(1);
    } catch (err) {
      appToast.error(getApiErrorMessage(err, 'Không thể tạo lệnh nạp tiền.'));
    } finally {
      setSubmittingTopUp(false);
    }
  };

  const handleCreateWithdrawal = async (e: React.FormEvent) => {
    e.preventDefault();
    const amount = Number(withdrawAmount);
    if (!Number.isFinite(amount) || amount < 20_000) {
      appToast.error('Số tiền rút tối thiểu là 20.000đ.');
      return;
    }
    if (amount > balance) {
      appToast.error('Số dư ví hiện tại không đủ để rút số tiền này.');
      return;
    }
    if (!bankName.trim() || !bankAccountNumber.trim() || !bankAccountHolder.trim()) {
      appToast.error('Vui lòng nhập đầy đủ Tên ngân hàng, Số tài khoản và Tên chủ tài khoản.');
      return;
    }

    setSubmittingWithdraw(true);
    try {
      const res = await walletService.createWithdrawal({
        amount,
        bankName: bankName.trim(),
        bankAccountNumber: bankAccountNumber.trim(),
        bankAccountHolder: bankAccountHolder.trim(),
        userNote: withdrawNote.trim() || undefined,
      });
      if (!res.isSuccess || !res.data) {
        appToast.error(res.message || 'Không thể tạo yêu cầu rút tiền.');
        return;
      }

      appToast.success(
        `Đã gửi yêu cầu rút ${formatCurrency(amount)} (Mã: ${res.data.requestCode}). Số tiền đã được tạm giữ chờ Admin chuyển khoản.`
      );
      setWithdrawAmount('');
      setWithdrawNote('');
      setActiveAction('none');
      setHistoryTab('withdrawals');
      invalidateTopics(['wallet', 'admin']);
      await loadWallet(1);
    } catch (err) {
      appToast.error(getApiErrorMessage(err, 'Không thể tạo yêu cầu rút tiền.'));
    } finally {
      setSubmittingWithdraw(false);
    }
  };

  return (
    <div className="space-y-6">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
        <div>
          <h2 className="font-display text-lg font-bold text-slate-900">Ví tiền EatRush</h2>
          <p className="text-sm text-slate-500">
            Nạp tiền đặt món / ký quỹ COD, nhận doanh thu đối soát và rút tiền về ngân hàng.
          </p>
        </div>
        <div className="flex flex-wrap gap-2">
          <button
            type="button"
            onClick={() => setActiveAction((prev) => (prev === 'topup' ? 'none' : 'topup'))}
            className="inline-flex items-center gap-1.5 rounded-xl bg-[#fb6900] px-4 py-2 text-xs font-bold text-white shadow-sm transition hover:bg-[#e35f00]"
          >
            <PlusCircle size={15} /> Nạp tiền vào ví
          </button>
          <button
            type="button"
            onClick={() => setActiveAction((prev) => (prev === 'withdraw' ? 'none' : 'withdraw'))}
            className="inline-flex items-center gap-1.5 rounded-xl border border-slate-200 bg-white px-4 py-2 text-xs font-bold text-slate-800 shadow-xs transition hover:border-orange-300 hover:text-orange-700"
          >
            <Building2 size={15} /> Rút về ngân hàng
          </button>
        </div>
      </div>

      {error && (
        <div className="rounded-xl border border-red-200 bg-red-50 p-4 text-sm text-red-700">
          {error}
        </div>
      )}

      {!loading && !error && (
        <>
          <div className="grid gap-4 md:grid-cols-[1.4fr_0.8fr_0.8fr]">
            <div className="rounded-2xl border border-orange-200 bg-gradient-to-br from-orange-50 via-amber-50/40 to-white p-5">
              <div className="flex items-center gap-2 text-sm font-semibold text-orange-700">
                <Wallet size={18} /> Số dư ví hiện tại
              </div>
              <div
                className={`mt-3 text-3xl font-extrabold ${
                  balance < 0 ? 'text-rose-600' : 'text-slate-900'
                }`}
              >
                {formatCurrency(balance)}
              </div>
              <p className="mt-2 text-xs text-slate-500">
                {balance < 0
                  ? 'Ví đang âm do công nợ COD. Hãy nạp tiền để mở khóa nhận đơn COD.'
                  : 'Sẵn sàng dùng để thanh toán đơn hàng hoặc rút về ngân hàng.'}
              </p>
            </div>

            <div className="rounded-2xl border border-emerald-200 bg-emerald-50/60 p-4">
              <p className="text-xs font-semibold uppercase tracking-wider text-emerald-700">
                Tiền vào (trang này)
              </p>
              <p className="mt-3 text-xl font-bold text-emerald-900">+{formatCurrency(summary.incoming)}</p>
            </div>
            <div className="rounded-2xl border border-rose-200 bg-rose-50/60 p-4">
              <p className="text-xs font-semibold uppercase tracking-wider text-rose-700">
                Tiền ra (trang này)
              </p>
              <p className="mt-3 text-xl font-bold text-rose-900">-{formatCurrency(summary.outgoing)}</p>
            </div>
          </div>

          {/* Top-Up Form */}
          {activeAction === 'topup' && (
            <form
              onSubmit={handleCreateTopUp}
              className="space-y-4 rounded-2xl border border-orange-200 bg-orange-50/40 p-5"
            >
              <div className="flex items-center justify-between">
                <h3 className="text-sm font-bold text-slate-900">Nạp tiền vào ví EatRush</h3>
                <button
                  type="button"
                  onClick={() => setActiveAction('none')}
                  className="text-xs font-semibold text-slate-500 hover:text-slate-800"
                >
                  Đóng
                </button>
              </div>

              <div className="flex flex-wrap gap-2">
                {QUICK_AMOUNTS.map((amt) => (
                  <button
                    key={amt}
                    type="button"
                    onClick={() => setTopUpAmount(String(amt))}
                    className={`rounded-xl border px-3 py-1.5 text-xs font-bold transition ${
                      Number(topUpAmount) === amt
                        ? 'border-[#fb6900] bg-[#fb6900] text-white'
                        : 'border-slate-200 bg-white text-slate-700 hover:border-orange-300'
                    }`}
                  >
                    {formatCurrency(amt)}
                  </button>
                ))}
              </div>

              <div className="grid gap-4 sm:grid-cols-3">
                <div>
                  <label className="mb-1 block text-xs font-semibold text-slate-700">Số tiền nạp (VNĐ)</label>
                  <input
                    type="number"
                    min={10000}
                    step={10000}
                    value={topUpAmount}
                    onChange={(e) => setTopUpAmount(e.target.value)}
                    className="w-full rounded-xl border border-slate-200 bg-white px-3 py-2 text-sm font-bold text-slate-900 focus:border-orange-500 focus:outline-none"
                  />
                </div>
                <div>
                  <label className="mb-1 block text-xs font-semibold text-slate-700">Phương thức</label>
                  <select
                    value={topUpMethod}
                    onChange={(e) => setTopUpMethod(e.target.value as 'VnPay' | 'BankTransfer')}
                    className="w-full rounded-xl border border-slate-200 bg-white px-3 py-2 text-sm font-semibold text-slate-900 focus:border-orange-500 focus:outline-none"
                  >
                    <option value="BankTransfer">Chuyển khoản ngân hàng (Admin duyệt)</option>
                    <option value="VnPay">Cổng thanh toán VNPAY (Tự động)</option>
                  </select>
                </div>
                <div>
                  <label className="mb-1 block text-xs font-semibold text-slate-700">Ghi chú (tùy chọn)</label>
                  <input
                    type="text"
                    placeholder="VD: Nạp ký quỹ COD / Đặt đồ ăn"
                    value={topUpNote}
                    onChange={(e) => setTopUpNote(e.target.value)}
                    className="w-full rounded-xl border border-slate-200 bg-white px-3 py-2 text-sm text-slate-900 focus:border-orange-500 focus:outline-none"
                  />
                </div>
              </div>

              <div className="flex items-center justify-between pt-1">
                <p className="inline-flex items-center gap-1.5 text-xs text-slate-600">
                  <CreditCard size={14} className="text-orange-600" />
                  {topUpMethod === 'VnPay'
                    ? 'Tự động cộng tiền vào ví ngay khi hoàn tất thanh toán trên VNPAY.'
                    : 'Tạo mã nạp tiền TOPUP-... để Admin đối chiếu chuyển khoản và cộng ví.'}
                </p>
                <button
                  type="submit"
                  disabled={submittingTopUp}
                  className="inline-flex items-center gap-1.5 rounded-xl bg-[#fb6900] px-5 py-2 text-xs font-bold text-white shadow-sm transition hover:bg-[#e35f00] disabled:opacity-50"
                >
                  <Send size={13} /> {submittingTopUp ? 'Đang xử lý...' : 'Tạo lệnh nạp tiền'}
                </button>
              </div>
            </form>
          )}

          {/* Withdrawal Form */}
          {activeAction === 'withdraw' && (
            <form
              onSubmit={handleCreateWithdrawal}
              className="space-y-4 rounded-2xl border border-slate-200 bg-slate-50/70 p-5"
            >
              <div className="flex items-center justify-between">
                <h3 className="text-sm font-bold text-slate-900">Yêu cầu rút tiền về tài khoản ngân hàng</h3>
                <button
                  type="button"
                  onClick={() => setActiveAction('none')}
                  className="text-xs font-semibold text-slate-500 hover:text-slate-800"
                >
                  Đóng
                </button>
              </div>

              <div className="grid gap-3 sm:grid-cols-2">
                <div>
                  <label className="mb-1 block text-xs font-semibold text-slate-700">
                    Số tiền rút (tối thiểu 20.000đ)
                  </label>
                  <input
                    type="number"
                    min={20000}
                    step={10000}
                    placeholder={`Tối đa ${Math.max(0, Math.floor(balance))}`}
                    value={withdrawAmount}
                    onChange={(e) => setWithdrawAmount(e.target.value)}
                    className="w-full rounded-xl border border-slate-200 bg-white px-3 py-2 text-sm font-bold text-slate-900 focus:border-orange-500 focus:outline-none"
                  />
                </div>
                <div>
                  <label className="mb-1 block text-xs font-semibold text-slate-700">Ngân hàng</label>
                  <input
                    type="text"
                    placeholder="VD: Vietcombank, MB Bank, Techcombank..."
                    value={bankName}
                    onChange={(e) => setBankName(e.target.value)}
                    className="w-full rounded-xl border border-slate-200 bg-white px-3 py-2 text-sm text-slate-900 focus:border-orange-500 focus:outline-none"
                  />
                </div>
                <div>
                  <label className="mb-1 block text-xs font-semibold text-slate-700">Số tài khoản</label>
                  <input
                    type="text"
                    placeholder="VD: 0123456789"
                    value={bankAccountNumber}
                    onChange={(e) => setBankAccountNumber(e.target.value)}
                    className="w-full rounded-xl border border-slate-200 bg-white px-3 py-2 text-sm font-mono text-slate-900 focus:border-orange-500 focus:outline-none"
                  />
                </div>
                <div>
                  <label className="mb-1 block text-xs font-semibold text-slate-700">Tên chủ tài khoản</label>
                  <input
                    type="text"
                    placeholder="VD: NGUYEN VAN A"
                    value={bankAccountHolder}
                    onChange={(e) => setBankAccountHolder(e.target.value)}
                    className="w-full rounded-xl border border-slate-200 bg-white px-3 py-2 text-sm uppercase text-slate-900 focus:border-orange-500 focus:outline-none"
                  />
                </div>
              </div>

              <div>
                <label className="mb-1 block text-xs font-semibold text-slate-700">Ghi chú (tùy chọn)</label>
                <input
                  type="text"
                  placeholder="Ghi chú thêm cho bộ phận kế toán..."
                  value={withdrawNote}
                  onChange={(e) => setWithdrawNote(e.target.value)}
                  className="w-full rounded-xl border border-slate-200 bg-white px-3 py-2 text-sm text-slate-900 focus:border-orange-500 focus:outline-none"
                />
              </div>

              <div className="flex items-center justify-between pt-1">
                <p className="text-xs text-slate-500">
                  Số tiền rút sẽ được tạm giữ ngay. Nếu Admin từ chối, tiền sẽ tự động hoàn lại vào ví.
                </p>
                <button
                  type="submit"
                  disabled={submittingWithdraw || balance < 20_000}
                  className="rounded-xl bg-slate-900 px-5 py-2 text-xs font-bold text-white transition hover:bg-slate-800 disabled:opacity-50"
                >
                  {submittingWithdraw ? 'Đang gửi...' : 'Gửi yêu cầu rút tiền'}
                </button>
              </div>
            </form>
          )}

          {/* History Tabs */}
          <div className="rounded-2xl border border-slate-200 bg-white p-4 sm:p-5">
            <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
              <div className="inline-flex rounded-xl bg-slate-100 p-1">
                <button
                  type="button"
                  onClick={() => setHistoryTab('transactions')}
                  className={`rounded-lg px-3 py-1.5 text-xs font-bold transition ${
                    historyTab === 'transactions'
                      ? 'bg-white text-slate-900 shadow-xs'
                      : 'text-slate-500 hover:text-slate-800'
                  }`}
                >
                  Biến động số dư ({transactions.length})
                </button>
                <button
                  type="button"
                  onClick={() => setHistoryTab('topups')}
                  className={`rounded-lg px-3 py-1.5 text-xs font-bold transition ${
                    historyTab === 'topups'
                      ? 'bg-white text-slate-900 shadow-xs'
                      : 'text-slate-500 hover:text-slate-800'
                  }`}
                >
                  Lệnh nạp ví ({topUps.length})
                </button>
                <button
                  type="button"
                  onClick={() => setHistoryTab('withdrawals')}
                  className={`rounded-lg px-3 py-1.5 text-xs font-bold transition ${
                    historyTab === 'withdrawals'
                      ? 'bg-white text-slate-900 shadow-xs'
                      : 'text-slate-500 hover:text-slate-800'
                  }`}
                >
                  Yêu cầu rút tiền ({withdrawals.length})
                </button>
              </div>
              {historyTab === 'transactions' && (
                <span className="text-xs text-slate-500">Trang {page}/{totalPages}</span>
              )}
            </div>

            {historyTab === 'transactions' ? (
              transactions.length === 0 ? (
                <div className="rounded-xl border border-dashed border-slate-200 px-4 py-8 text-center text-sm text-slate-500">
                  Chưa có giao dịch nào.
                </div>
              ) : (
                <>
                  <div className="space-y-2.5">
                    {transactions.map((transaction) => {
                      const signedAmount = getTransactionAmount(transaction.type, transaction.amount);
                      const isIncome = getTransactionDirection(transaction.type) === 'in';

                      return (
                        <div
                          key={transaction.id}
                          className="flex flex-col gap-3 rounded-xl border border-slate-100 bg-slate-50/50 p-3.5 sm:flex-row sm:items-center sm:justify-between"
                        >
                          <div className="flex items-start gap-3">
                            <div
                              className={`mt-0.5 rounded-lg p-2 ${
                                isIncome ? 'bg-emerald-100 text-emerald-700' : 'bg-rose-100 text-rose-700'
                              }`}
                            >
                              {isIncome ? <ArrowDownLeft size={16} /> : <ArrowUpRight size={16} />}
                            </div>
                            <div>
                              <span className="text-sm font-semibold text-slate-900">
                                {formatTransactionType(transaction.type)}
                              </span>
                              <p className="mt-0.5 text-xs text-slate-600">
                                {transaction.description || 'Không có mô tả'}
                              </p>
                              <p className="mt-1 text-[11px] text-slate-400">
                                {dateFormatter.format(new Date(transaction.createdAt))}
                              </p>
                            </div>
                          </div>

                          <div className="text-left sm:text-right">
                            <div className={`text-sm font-bold ${getTransactionTone(transaction.type)}`}>
                              {signedAmount >= 0 ? '+' : '-'}
                              {formatCurrency(Math.abs(signedAmount))}
                            </div>
                            <div className="text-[11px] text-slate-500">
                              Số dư sau: {formatCurrency(transaction.balanceAfter)}
                            </div>
                          </div>
                        </div>
                      );
                    })}
                  </div>

                  {totalPages > 1 && (
                    <div className="mt-5 flex items-center justify-center gap-3">
                      <button
                        type="button"
                        onClick={() => handlePageChange(page - 1)}
                        disabled={page <= 1 || loadingMore}
                        className="inline-flex items-center gap-1 rounded-lg border border-slate-200 px-3 py-1.5 text-xs font-semibold text-slate-700 transition hover:bg-slate-50 disabled:opacity-40"
                      >
                        <ChevronLeft size={14} /> Trước
                      </button>
                      <span className="text-xs text-slate-500">
                        {page} / {totalPages}
                      </span>
                      <button
                        type="button"
                        onClick={() => handlePageChange(page + 1)}
                        disabled={page >= totalPages || loadingMore}
                        className="inline-flex items-center gap-1 rounded-lg border border-slate-200 px-3 py-1.5 text-xs font-semibold text-slate-700 transition hover:bg-slate-50 disabled:opacity-40"
                      >
                        Sau <ChevronRight size={14} />
                      </button>
                    </div>
                  )}
                </>
              )
            ) : historyTab === 'topups' ? (
              topUps.length === 0 ? (
                <div className="rounded-xl border border-dashed border-slate-200 px-4 py-8 text-center text-sm text-slate-500">
                  Chưa có lệnh nạp ví nào.
                </div>
              ) : (
                <div className="space-y-2.5">
                  {topUps.map((t) => {
                    const badge = STATUS_BADGE[t.status] ?? STATUS_BADGE.Pending;
                    return (
                      <div
                        key={t.id}
                        className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-slate-100 bg-slate-50/50 p-3.5"
                      >
                        <div>
                          <div className="flex flex-wrap items-center gap-2">
                            <span className="font-mono text-xs font-bold text-slate-900">{t.referenceCode}</span>
                            <span className={`rounded-full border px-2 py-0.5 text-[11px] font-semibold ${badge.cls}`}>
                              {badge.label}
                            </span>
                            <span className="text-[11px] text-slate-500">{t.method}</span>
                          </div>
                          {t.note && <p className="mt-1 text-xs text-slate-600">{t.note}</p>}
                          <p className="mt-1 text-[11px] text-slate-400">
                            {dateFormatter.format(new Date(t.createdAt))}
                            {t.reviewedByAdminName ? ` · Duyệt bởi ${t.reviewedByAdminName}` : ''}
                          </p>
                        </div>
                        <div className="text-right">
                          <p className="text-sm font-bold text-emerald-600">+{formatCurrency(t.amount)}</p>
                          {t.gatewayTransactionNo && (
                            <p className="text-[11px] text-slate-400">Mã GD: {t.gatewayTransactionNo}</p>
                          )}
                        </div>
                      </div>
                    );
                  })}
                </div>
              )
            ) : withdrawals.length === 0 ? (
              <div className="rounded-xl border border-dashed border-slate-200 px-4 py-8 text-center text-sm text-slate-500">
                Chưa có yêu cầu rút tiền nào.
              </div>
            ) : (
              <div className="space-y-2.5">
                {withdrawals.map((w) => {
                  const badge = STATUS_BADGE[w.status] ?? STATUS_BADGE.Pending;
                  return (
                    <div
                      key={w.id}
                      className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-slate-100 bg-slate-50/50 p-3.5"
                    >
                      <div>
                        <div className="flex flex-wrap items-center gap-2">
                          <span className="font-mono text-xs font-bold text-slate-900">{w.requestCode}</span>
                          <span className={`rounded-full border px-2 py-0.5 text-[11px] font-semibold ${badge.cls}`}>
                            {badge.label}
                          </span>
                        </div>
                        <p className="mt-1 text-xs font-medium text-slate-700">
                          {w.bankName} · <span className="font-mono">{w.bankAccountNumber}</span> · {w.bankAccountHolder}
                        </p>
                        {w.bankTransferReference && (
                          <p className="mt-0.5 text-xs text-emerald-700">Mã UNC: {w.bankTransferReference}</p>
                        )}
                        {w.adminNote && <p className="mt-0.5 text-xs text-slate-500">Ghi chú Admin: {w.adminNote}</p>}
                        <p className="mt-1 text-[11px] text-slate-400">
                          {dateFormatter.format(new Date(w.createdAt))}
                        </p>
                      </div>
                      <div className="text-right">
                        <p className="text-sm font-bold text-slate-900">{formatCurrency(w.amount)}</p>
                      </div>
                    </div>
                  );
                })}
              </div>
            )}
          </div>
        </>
      )}

      {loading && (
        <div className="flex min-h-48 items-center justify-center rounded-2xl border border-slate-200 bg-white">
          <div className="h-8 w-8 animate-spin rounded-full border-2 border-[#fb6900] border-t-transparent" />
        </div>
      )}
    </div>
  );
}
