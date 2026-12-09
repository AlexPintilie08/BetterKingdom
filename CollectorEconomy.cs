using System;

namespace BetterKingdom.Collectors
{
    internal sealed class CollectorEconomy
    {
        private const int FeePercent = 30;
        private int _feeRemainder;
        private Guid? _pendingId;
        private int _pendingAmount;
        private bool _pendingCommission;

        internal long GrossCollected { get; private set; }
        internal long CommissionDue { get; private set; }
        internal long CommissionDeposited { get; private set; }
        internal long NetDue { get; private set; }
        internal long NetPaid { get; private set; }
        internal int FeeRemainder { get { return _feeRemainder; } }
        internal Guid? PendingId { get { return _pendingId; } }
        internal int PendingAmount { get { return _pendingAmount; } }
        internal bool PendingCommission { get { return _pendingCommission; } }

        internal void RecordPhysicalCoin()
        {
            long feeNumerator = checked(FeePercent + _feeRemainder);
            int commission = checked((int)(feeNumerator / 100));
            _feeRemainder = (int)(feeNumerator % 100);
            GrossCollected = checked(GrossCollected + 1);
            CommissionDue = checked(CommissionDue + commission);
            NetDue = checked(NetDue + 1 - commission);
        }

        internal bool TryBeginNetPayment(int amount, out Guid token)
        { return TryBegin(amount, false, NetDue, out token); }
        internal bool TryBeginCommissionDeposit(int amount, out Guid token)
        { return TryBegin(amount, true, CommissionDue, out token); }

        private bool TryBegin(int amount, bool commission, long available, out Guid token)
        {
            token = Guid.Empty;
            if (_pendingId.HasValue || amount <= 0 || amount > available) return false;
            token = Guid.NewGuid();
            _pendingId = token;
            _pendingAmount = amount;
            _pendingCommission = commission;
            return true;
        }

        internal bool Commit(Guid token)
        {
            if (!_pendingId.HasValue || _pendingId.Value != token || _pendingAmount <= 0) return false;
            if (_pendingCommission)
            {
                CommissionDue -= _pendingAmount;
                CommissionDeposited = checked(CommissionDeposited + _pendingAmount);
            }
            else
            {
                NetDue -= _pendingAmount;
                NetPaid = checked(NetPaid + _pendingAmount);
            }
            _pendingId = null;
            _pendingAmount = 0;
            _pendingCommission = false;
            return IsBalanced;
        }

        internal void Cancel(Guid token)
        {
            if (_pendingId.HasValue && _pendingId.Value == token)
            {
                _pendingId = null;
                _pendingAmount = 0;
                _pendingCommission = false;
            }
        }

        internal bool Restore(CollectorRecord record)
        {
            if (record == null || !record.IsValid()) return false;
            Guid pending = Guid.Empty;
            if (!string.IsNullOrEmpty(record.PendingTransactionId) && !Guid.TryParse(record.PendingTransactionId, out pending)) return false;
            GrossCollected = record.GrossCollected;
            CommissionDue = record.CommissionDue;
            CommissionDeposited = record.CommissionDeposited;
            NetDue = record.NetDue;
            NetPaid = record.NetPaid;
            _feeRemainder = record.FeeRemainder;
            _pendingId = pending == Guid.Empty ? (Guid?)null : pending;
            _pendingAmount = record.PendingAmount;
            _pendingCommission = record.PendingCommission;
            return IsBalanced;
        }

        internal void Capture(CollectorRecord record)
        {
            record.GrossCollected = GrossCollected;
            record.CommissionDue = CommissionDue;
            record.CommissionDeposited = CommissionDeposited;
            record.NetDue = NetDue;
            record.NetPaid = NetPaid;
            record.FeeRemainder = _feeRemainder;
            record.PendingTransactionId = _pendingId.HasValue ? _pendingId.Value.ToString("N") : "";
            record.PendingAmount = _pendingAmount;
            record.PendingCommission = _pendingCommission;
        }

        internal bool IsBalanced
        { get { return CollectorRules.IsTransactionConserved(GrossCollected, CommissionDue, CommissionDeposited, NetDue, NetPaid); } }
    }
}
