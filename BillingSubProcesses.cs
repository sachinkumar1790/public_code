using Microsoft.Extensions.Options;
using Rooster.ECommerce.Cart;
using Rooster.ECommerce.Cart.CreateIntent;
using Rooster.ECommerce.Cart.Finalize;
using Rooster.ECommerce.Order;
using Rooster.ECommerce.Order.Cancel;
using Rooster.ECommerce.Order.Finalize;
using Rooster.ECommerce.Order.Place;
using Rooster.ECommerce.ReturnOrder;
using Rooster.ECommerce.ReturnOrder.Finalize;
using Rooster.ECommerce.Subscriptions;
using Rooster.ECommerce.Subscriptions.CreateMonthly;
using Rooster.ECommerce.Subscriptions.FinalizeReturn;
using Rooster.ECommerce.Subscriptions.PayUnpaid;
using Rooster.Models;
using Rooster.Processing;
using Rooster.Services;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Rooster.ECommerce.Billing
{
    public class BillingSubProcesses :
        IFinalizeCartSubProcess,
        ICancelOrderSubProcess,
        IPlaceOrderSubProcess,
        IFinalizeOrderSubProcess,
        IFinalizeReturnOrderSubProcess,
        IFinalizeReturnInvoiceSubProcess,
        IPayCustomerUnpaidInvoicesSubProcess,
        ICreateMonthlyInvoiceSubProcess,
        ICreateIntentSubProcess
    {
        private readonly IPaymentHostService _paymentHostService;
        private readonly IPaymentService _paymentService;
        private readonly PaymentProvider.PaymentProviderOptions _paymentProviderOptions;
        private readonly ICustomers _customers;
        private readonly Data.Repositories.IDeviceRepository _deviceRepository;
        private readonly Pricing.ISubscriptionPricing _subscriptionPricing;
        private readonly Data.Repositories.IOrderRepository _orderRepository;
        private readonly Data.Repositories.ISequentialNumbering _sequentialNumbering;

        public BillingSubProcesses(
            ICustomers customers,
            IPaymentHostService paymentHostService,
            IPaymentService paymentService,
            IOptions<PaymentProvider.PaymentProviderOptions> options,
            Pricing.ISubscriptionPricing subscriptionPricing,
            Data.Repositories.IDeviceRepository deviceRepository,
            Data.Repositories.IOrderRepository orderRepository,
            Data.Repositories.ISequentialNumbering sequentialNumbering)
        {
            _customers = customers;
            _paymentHostService = paymentHostService;
            _paymentService = paymentService;
            _paymentProviderOptions = options.Value;
            _deviceRepository = deviceRepository;
            _subscriptionPricing = subscriptionPricing;
            _orderRepository = orderRepository;
            _sequentialNumbering = sequentialNumbering;
        }

        public Action<IProcessLogging<ICart>, ICart> OnCreateIntentCompletion => (logging, order) => logging.Write(order, "Payment Intent created.");
        public Action<IProcessLogging<ICart>, ICart> OnFinalizeCartCompletion => (logging, order) => logging.Write(order, "Finalized cart totals and created intent.");
        public Action<IProcessLogging<IOrder>, IOrder> OnPlaceOrderCompletion => (logging, order) => logging.Write(order, "Billing placed.");
        public Action<IProcessLogging<IOrder>, IOrder> OnFinalizeOrderCompletion => (logging, order) => logging.Write(order, "Billing finalized.");
        public Action<IProcessLogging<IOrder>, IOrder> OnCancelOrderCompletion => (logging, order) => logging.Write(order, "Billing cancelled.");
        public Action<IProcessLogging<IReturnOrder>, IReturnOrder> OnFinalizeReturnOrderCompletion => (logging, order) => logging.Write(order, "Billing refunded.");
        public Action<IProcessLogging<IReturnInvoice>, IReturnInvoice> OnFinalizeReturnInvoiceCompletion => (logging, order) => logging.Write(order, "Subscription charges refunded.");
        public Action<IProcessLogging<ICustomerUnpaidInvoices>, ICustomerUnpaidInvoices> OnPayUnpaidInvoicesCompletion =>
            (logging, unpaidInvoices) => logging.Write<CustomerUnpaidInvoicesMeta>(unpaidInvoices, "PayInvoice", "Unpaid invoices paid in full.");

        public Action<IProcessLogging<IMonthlyInvoiceProcess>, IMonthlyInvoiceProcess> OnCreateMonthlyInvoiceCompletion =>
            (logging, monthlyInvoice) => logging.Write<MonthlyInvoiceProcessEventMeta>(monthlyInvoice, "Billing", $"Billing process completed (invoice generation)");


        public async Task CreateIntent(ICart cart)
        {
            try
            {
                Cart.Cart cartInstance = cart as Cart.Cart;
                if (string.IsNullOrWhiteSpace(cart.ProviderBillingProfileId))
                    throw new BillingProcessException(BillingProcessException.BillingFailureReasons.MissingProviderBillingProfileId);

                var customerPaymentProfileId = cart.ProviderBillingProfileId;
                var details = await _paymentService.Create2StepPaymentAsync(customerPaymentProfileId, cart.Total, "");
                if (!details.Success)
                    throw new BillingProcessException(BillingProcessException.BillingFailureReasons.StripeFailure);

                cartInstance.SetPaymentProviderTransactionId(details.TransactionID, _paymentProviderOptions.DefaultProvider);  // this gets saved
                cartInstance.SetClientSecret(details.ClientSecret); // as of right now, this does not
            }
            catch (Exception x)
            {
                if (x is BillingProcessException)
                    throw;

                throw new BillingProcessException(BillingProcessException.BillingFailureReasons.Unknown, x);
            }
        }

        public async Task FinalizeCart(ICart cart)
        {
            try
            {
                Cart.Cart cartInstance = cart as Cart.Cart;
                if(string.IsNullOrWhiteSpace(cartInstance.DataEntity?.payment_provider_transid))
                    throw new BillingProcessException(BillingProcessException.BillingFailureReasons.MissingPaymentIntentId);

                var details = await _paymentService.Confirm2StepPaymentAsync(cartInstance.DataEntity.payment_provider_transid);
                if (!details.Success)
                    throw new BillingProcessException(BillingProcessException.BillingFailureReasons.StripeFailure);
            }
            catch (Exception x)
            {
                if (x is BillingProcessException)
                    throw;

                throw new BillingProcessException(BillingProcessException.BillingFailureReasons.Unknown, x);
            }
        }

        public async Task Place(IOrder order)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(order.payment_provider_transid))
                    throw new BillingProcessException(BillingProcessException.BillingFailureReasons.MissingProviderBillingProfileId);

                var customerPaymentProfileId = order.payment_provider_transid;
                var details = await _paymentService.UpdateChargePaymentProfileAsync(customerPaymentProfileId, Math.Round(order.Total, 2), order.Number.ToString());
                if (!details.Success)
                    throw new BillingProcessException(BillingProcessException.BillingFailureReasons.StripeFailure);

                order.SetPaymentProviderTransactionId(details.TransactionID);
            }
            catch (Exception x)
            {
                if (x is BillingProcessException)
                    throw;

                throw new BillingProcessException(BillingProcessException.BillingFailureReasons.Unknown, x);
            }
        }

        public async Task FinalizeOrder(IOrder order)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(order.payment_provider_transid))
                    throw new BillingProcessException(BillingProcessException.BillingFailureReasons.MissingProviderBillingProfileId);

                if (order.payment_provider_transid.StartsWith("pm_") || order.payment_provider_transid.StartsWith("ch_")) // already confirmed
                    return;

                var finalizeResult = await _paymentService.Finalize2StepPaymentAsync(order.payment_provider_transid, order.Total);
                if (finalizeResult.Success && finalizeResult.TransactionID != null && (finalizeResult.TransactionID.StartsWith("ch_") || order.payment_provider_transid.StartsWith("pm_")))
                {
                    order.SetPaymentProviderTransactionId(finalizeResult.TransactionID);
                    decimal stripeFees = _paymentService.GetVenderFeePaymentDetails(finalizeResult.TransactionID);
                    order.SetPaymentProviderFees(stripeFees);
                }
                else if(finalizeResult.MessageCode == "already_captured")
                {
                    await _fixUnsavedPaymentTransactionId(order);
                    return;
                }
                else
                {
                    if(finalizeResult.Success)
                    {
                        await _fixUnsavedPaymentTransactionId(order);
                    }
                    else
                        throw new BillingProcessException(BillingProcessException.BillingFailureReasons.StripeFailure);
                }
            }
            catch (Exception x)
            {
                if (x is BillingProcessException)
                    throw;

                throw new BillingProcessException(BillingProcessException.BillingFailureReasons.Unknown, x);
            }
        }

        public async Task Cancel(IOrder order)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(order.payment_provider_transid))
                    throw new BillingProcessException(BillingProcessException.BillingFailureReasons.MissingProviderBillingProfileId);

                await _paymentService.CancelChargePayment(order.payment_provider_transid);
            }
            catch 
            {
                throw;
            }
        }

        public Task FinalizeReturnOrder(IReturnOrder returnOrder)
        {
            try
            {
                ReturnOrder.ReturnOrder returnOrderInstance = returnOrder as ReturnOrder.ReturnOrder;
                if (!returnOrderInstance.TaxAmount.HasValue)
                    throw new BillingProcessException(BillingProcessException.BillingFailureReasons.RequiresTaxesProcessedFirst);

                //decimal refundAmount = returnOrder.Amount() + returnOrderInstance.TaxAmount.Value;

                decimal refundAmount = 0;
                if (returnOrderInstance.DiscountAmount.HasValue)
                    refundAmount = (returnOrder.Amount() - (returnOrderInstance.DiscountAmount.Value)) + returnOrderInstance.TaxAmount.Value;
                else
                    refundAmount = returnOrder.Amount() + returnOrderInstance.TaxAmount.Value;

                Entities.RefundResult refundResult = _paymentService.RefundOrder(returnOrderInstance.OrderProviderTransactionId, refundAmount);
                returnOrder.SetRefundInfo(refundResult.RefundId, refundResult.Amount, DateTime.Now, refundResult.ErrorMessage);
                return Task.CompletedTask;
            }
            catch (Exception ex)
            {
                throw new BillingProcessException(BillingProcessException.BillingFailureReasons.Unknown, ex);
            }
        }

        public Task FinalizeReturnInvoice(IReturnInvoice subscriptionReturn)
        {
            try
            {
                Subscriptions.ReturnInvoice returnInvoiceInstance = subscriptionReturn as Subscriptions.ReturnInvoice;
                decimal refundAmount = returnInvoiceInstance.TotalAmount;
                Entities.RefundResult refundResult = _paymentService.RefundOrder(returnInvoiceInstance.OrderProviderTransactionId, refundAmount);
                returnInvoiceInstance.SetRefundInfo(refundResult.RefundId, refundResult.Amount, DateTime.Now, refundResult.ErrorMessage);
                return Task.CompletedTask;
            }
            catch (Exception ex)
            {
                throw new BillingProcessException(BillingProcessException.BillingFailureReasons.Unknown, ex);
            }
        }

        public async Task PayUnpaidInvoicesAsync(ICustomerUnpaidInvoices unpaidInvoices)
        {
            var unpaidInvoicesProcessState = (CustomerUnpaidInvoices)unpaidInvoices;

            if (!unpaidInvoicesProcessState.UnpaidInvoices.Any())
                throw new BillingProcessException(BillingProcessException.BillingFailureReasons.NoInvoicesToCharge);

            if (!unpaidInvoicesProcessState.BillingProfileId.HasValue)
                throw new BillingProcessException(BillingProcessException.BillingFailureReasons.MissingProviderBillingProfileId);

            if (unpaidInvoicesProcessState.ProcessType == BillingProfileProcessType.Provider)
            {
                if (unpaidInvoicesProcessState.UnpaidInvoices.Sum(i => i.TotalAmount) > decimal.Zero)
                    await _payUnpaidInvoicesWithProviderAsync(unpaidInvoicesProcessState);
                else
                    await _payUnpaidInvoicesWithZeroAmountAsync(unpaidInvoicesProcessState);
            }
            else if (unpaidInvoicesProcessState.ProcessType == BillingProfileProcessType.VIP)
                await _payUnpaidInvoicesWithVIPAsync(unpaidInvoicesProcessState);
            else
                throw new NotImplementedException($"unpaid invoice process type {unpaidInvoicesProcessState.ProcessType} not implemented");
        }

        private async Task _fixUnsavedPaymentTransactionId(IOrder order)
        {
            var checkResult = await _paymentService.CheckForExistingChargeAsync(order.payment_provider_transid, Math.Round(order.Total, 2), order.Number.ToString());
            if (checkResult.FoundExisting)
            {
                if (!string.IsNullOrWhiteSpace(checkResult.CommittedTransactionId) && checkResult.CommittedTransactionId.StartsWith("pm_"))
                {
                    order.SetPaymentProviderTransactionId(checkResult.CommittedTransactionId);
                    return;
                }
            }

            throw new BillingProcessException(BillingProcessException.BillingFailureReasons.StripeFailure);
        }

        private Task _payUnpaidInvoicesWithProviderAsync(CustomerUnpaidInvoices unpaidInvoicesProcessState)
        {
            decimal totalAmountOfCharge = 0;
            try
            {
                var invoiceNumbers = unpaidInvoicesProcessState.UnpaidInvoices.Select(ui => ui.Number.ToString()).ToList();
                totalAmountOfCharge = unpaidInvoicesProcessState.UnpaidInvoices.Sum(i => i.TotalAmount);

                var chargeResult = _paymentService.MultiChargeSubscriptionProfile(unpaidInvoicesProcessState.ProviderProfileId, unpaidInvoicesProcessState.ProviderPaymentProfileId, totalAmountOfCharge, invoiceNumbers);

                if (chargeResult.Success)
                {
                    // create payment
                    unpaidInvoicesProcessState.ProcessPayment = new PaymentCharge(
                        totalAmountOfCharge,
                        DateTime.Now,
                        unpaidInvoicesProcessState.BillingProfileId.Value,
                        unpaidInvoicesProcessState.ProviderPaymentProfileId,
                        unpaidInvoicesProcessState.ProviderProfileId,
                        chargeResult.TransactionID,
                        unpaidInvoicesProcessState.UnpaidInvoices,
                        Guid.NewGuid());

                    foreach (var invoice in unpaidInvoicesProcessState.UnpaidInvoices)
                    {
                        invoice.SetInvoicePaid(unpaidInvoicesProcessState.BillingProfileId.Value, chargeResult.TransactionID, DateTime.Now);
                        invoice.SetPaymentProviderType(_paymentProviderOptions.DefaultProvider);
                    }
                }
                else
                {
                    unpaidInvoicesProcessState.ProcessPayment = new PaymentChargeFailure(
                        _isChargeResultFailureMessageBillingRelatedAsync(chargeResult),
                        totalAmountOfCharge,
                        chargeResult.Message,
                        DateTime.Now,
                        unpaidInvoicesProcessState.BillingProfileId.Value,
                        unpaidInvoicesProcessState.ProviderPaymentProfileId,
                        unpaidInvoicesProcessState.ProviderProfileId,
                        chargeResult.TransactionID,
                        unpaidInvoicesProcessState.UnpaidInvoices,
                        Guid.NewGuid());

                    foreach (var invoice in unpaidInvoicesProcessState.UnpaidInvoices)
                        invoice.SetInvoicePaymentFailed(unpaidInvoicesProcessState.BillingProfileId.Value, chargeResult.Message);
                }

                return Task.CompletedTask;
            }
            catch (Exception x)
            {
                // create a failed payment transaction that not billing related
                if (unpaidInvoicesProcessState.ProcessPayment == null)
                    unpaidInvoicesProcessState.ProcessPayment = new PaymentChargeFailure(
                        false,
                        totalAmountOfCharge,
                        x.Message,
                        DateTime.Now,
                        unpaidInvoicesProcessState.BillingProfileId.Value,
                        unpaidInvoicesProcessState.ProviderPaymentProfileId,
                        unpaidInvoicesProcessState.ProviderProfileId,
                        null,
                        unpaidInvoicesProcessState.UnpaidInvoices,
                        Guid.NewGuid());

                if (x is BillingProcessException)
                    throw;

                throw new BillingProcessException(BillingProcessException.BillingFailureReasons.Unknown, x);
            }
        }

        private Task _payUnpaidInvoicesWithVIPAsync(CustomerUnpaidInvoices unpaidInvoicesProcessState)
        {
            var transactionDateTime = DateTime.Now;
            var totalAmountOfCharge = unpaidInvoicesProcessState.UnpaidInvoices.Sum(i => i.TotalAmount);

            // create payment
            unpaidInvoicesProcessState.ProcessPayment = new PaymentCharge(
                totalAmountOfCharge,
                transactionDateTime,
                unpaidInvoicesProcessState.BillingProfileId.Value,
                null,
                null,
                null,
                unpaidInvoicesProcessState.UnpaidInvoices,
                Guid.NewGuid());

            foreach (var invoice in unpaidInvoicesProcessState.UnpaidInvoices)
                invoice.SetInvoicePaid(unpaidInvoicesProcessState.BillingProfileId.Value, null, transactionDateTime);

            return Task.CompletedTask;
        }

        private Task _payUnpaidInvoicesWithZeroAmountAsync(CustomerUnpaidInvoices unpaidInvoicesProcessState)
        {
            var transactionDateTime = DateTime.Now;
            var totalAmountOfCharge = unpaidInvoicesProcessState.UnpaidInvoices.Sum(i => i.TotalAmount);
            if (totalAmountOfCharge > 0)
                throw new InvalidOperationException("Zero Amount charges must have 0 total amount.");

            // create payment
            unpaidInvoicesProcessState.ProcessPayment = new ZeroAmountCharge(
                transactionDateTime,
                unpaidInvoicesProcessState.BillingProfileId.Value,
                null,
                null,
                null,
                unpaidInvoicesProcessState.UnpaidInvoices,
                Guid.NewGuid());

            foreach (var invoice in unpaidInvoicesProcessState.UnpaidInvoices)
                invoice.SetInvoicePaid(unpaidInvoicesProcessState.BillingProfileId.Value, null, transactionDateTime);

            return Task.CompletedTask;
        }

        private bool _isChargeResultFailureMessageBillingRelatedAsync(ChargeResultViewModel chargeResult) => true;

        public async Task CreateMonthlyInvoiceAsync(IMonthlyInvoiceProcess monthlyInvoiceProcess)
        {
            bool isVipInvoive = ((MonthlyInvoiceProcess)monthlyInvoiceProcess).IsVipInvoice;
            monthlyInvoiceProcess.SubscriptionInvoiceNumber = isVipInvoive == true ? 0 : GetOrderNum();
            var subscriptionInvoice = new Data.ECommerce.Entities.SubscriptionInvoice(
                monthlyInvoiceProcess.CustomerId,
                monthlyInvoiceProcess.SubscriptionInvoiceNumber,
                monthlyInvoiceProcess.InvoiceBillingDate);

            // set address
            var customer = (await _customers.GetAsync(monthlyInvoiceProcess.CustomerId)) as Customer;
            subscriptionInvoice.address1 = customer.CustomerEntity.address1;
            subscriptionInvoice.address2 = customer.CustomerEntity.address2;
            subscriptionInvoice.city = customer.CustomerEntity.city;
            subscriptionInvoice.state = customer.CustomerEntity.state;
            subscriptionInvoice.zip = customer.CustomerEntity.zipcode;
            subscriptionInvoice.country = customer.CustomerEntity.countryisocode;

            var devices = _deviceRepository.GetCustomerDevices(customer.Id);
            var counter = 0;
            bool isActive = true;
            if (devices.Any())
            {
                foreach (var devicetype in devices.Select(x => x.devicetypeid).Distinct().OrderBy(x => x))
                {
                    var activatedDevices = devices
                        .Where(x => x.devicetypeid == devicetype
                            && x.activatedate != null
                            && x.activatedate < monthlyInvoiceProcess.InvoiceBillingDate)
                        .OrderBy(x => x.mfgserialnumber);

                    foreach (var activatedDevice in activatedDevices)
                    {
                        isActive = true;
                        if (activatedDevice.status == Entities.DeviceStatus.InActive)
                            isActive = _deviceRepository.IsDeviceActive(activatedDevice.mfgserialnumber, monthlyInvoiceProcess.InvoiceBillingDate.AddMonths(-1), monthlyInvoiceProcess.InvoiceBillingDate);

                        if (isActive)
                        {
                            decimal price = _subscriptionPricing.MontlyPrice(activatedDevice.devicetypeid);
                            double quantity = 1.0;
                            string message = string.Empty;
                            message = String.Format("({0})", activatedDevice.cleandeviceid);
                            subscriptionInvoice.AddLedgerItem(activatedDevice, subscriptionInvoice.subinvoiceid, quantity, message, price, counter);
                            counter++;
                        }
                    }
                }
            }
            monthlyInvoiceProcess.Invoice.HasSaved = false;
            subscriptionInvoice.IsTest = ((MonthlyInvoiceProcess)monthlyInvoiceProcess).IsTest;
            subscriptionInvoice.IsVipInvoice = ((MonthlyInvoiceProcess)monthlyInvoiceProcess).IsVipInvoice;
            ((Invoice)monthlyInvoiceProcess.Invoice).SetEntity(subscriptionInvoice);
        }

        private int GetOrderNum()
        {
            // get most recent order number
            return _sequentialNumbering.GetNextAsync(Data.Repositories.SequentialNumberingTypes.Order).Result;

        }

    }
}
