using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace XRMLoanCalculation
{
    public class UpdateTotalFees2 : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            tracing.Trace("UpdateTotalFees2 Plugin: Execution started.");

            if (!(context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity target))
            {
                tracing.Trace("No Target entity found. Exiting plugin.");
                return;
            }

            if (target.LogicalName != "xrm_loanagreement") // replace with actual name if different
            {
                tracing.Trace($"Plugin triggered on entity: {target.LogicalName}, not xrm_loanagreement. Exiting.");
                return;
            }

            Guid recordId = target.Id;
            tracing.Trace($"Processing Loan Agreement record ID: {recordId}");

            try
            {
                decimal currentAC = GetMoneyValue(tracing, target, service, recordId, "xrm_currentac");
                decimal savingsAC = GetMoneyValue(tracing, target, service, recordId, "xrm_savingsac");
                decimal counterWarrants = GetMoneyValue(tracing, target, service, recordId, "xrm_counterwarrants");
                decimal miscellaneousFees = GetMoneyValue(tracing, target, service, recordId, "xrm_miscellaneousfeesac");
                decimal legalFees = GetMoneyValue(tracing, target, service, recordId, "xrm_legalfeesac");

                decimal total = currentAC + savingsAC + counterWarrants + miscellaneousFees + legalFees;

                tracing.Trace($"Calculated Values:");
                tracing.Trace($"  Current AC: {currentAC}");
                tracing.Trace($"  Savings AC: {savingsAC}");
                tracing.Trace($"  Counter Warrants: {counterWarrants}");
                tracing.Trace($"  Miscellaneous Fees: {miscellaneousFees}");
                tracing.Trace($"  Legal Fees: {legalFees}");
                tracing.Trace($"  Total Calculated: {total}");

                Entity updateEntity = new Entity(target.LogicalName, recordId);
                updateEntity["xrm_totalfeedue2"] = new Money(total);
                tracing.Trace("Updating xrm_totalfeedue2 field...");

                service.Update(updateEntity);

                tracing.Trace("UpdateTotalFees2 Plugin: Execution completed successfully.");
            }
            catch (Exception ex)
            {
                tracing.Trace($"Exception in plugin: {ex.Message} | STACK: {ex.StackTrace}");
                throw;
            }
        }

        private decimal GetMoneyValue(ITracingService tracing, Entity target, IOrganizationService service, Guid recordId, string fieldName)
        {
            // If field present in Target
            if (target.Contains(fieldName) && target[fieldName] is Money moneyTarget)
            {
                tracing.Trace($"Field {fieldName} found in Target with value: {moneyTarget.Value}");
                return moneyTarget.Value;
            }

            tracing.Trace($"Field {fieldName} not found in Target. Retrieving from database...");

            Entity existing = service.Retrieve(target.LogicalName, recordId, new ColumnSet(fieldName));

            if (existing.Contains(fieldName) && existing[fieldName] is Money moneyExisting)
            {
                tracing.Trace($"Field {fieldName} found in DB with value: {moneyExisting.Value}");
                return moneyExisting.Value;
            }

            tracing.Trace($"Field {fieldName} is null or missing. Using default value: 0");
            return 0m;
        }
    }
}
