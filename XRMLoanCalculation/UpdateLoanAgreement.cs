using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;


namespace XRMLoanCalculation
{
    public class UpdateLoanAgreement : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            var factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var service = factory.CreateOrganizationService(context.UserId);

            tracing.Trace("Plugin execution started. Message: {0}, Entity: {1}, Depth: {2}",
                context.MessageName, context.PrimaryEntityName, context.Depth);

            if (context.Depth > 1)
            {
                tracing.Trace("Exiting: Plugin called recursively (Depth > 1).");
                return;
            }

            try
            {
                Entity target = context.InputParameters.Contains("Target") ? context.InputParameters["Target"] as Entity : null;

                // ---------------------------
                // CASE 1: Loan Agreement update
                // ---------------------------
                if (context.PrimaryEntityName == "xrm_loanagreement")
                {
                    tracing.Trace("Processing Loan Agreement logic...");

                    bool fieldChangeDetected =
                        target != null && (target.Contains("xrm_ultraduplum") || target.Contains("xrm_interestdueasattoday"));

                    if (!fieldChangeDetected)
                    {
                        tracing.Trace("No relevant field change detected.");
                        return;
                    }

                    Entity loanAgreement = service.Retrieve(
                        "xrm_loanagreement",
                        target.Id,
                        new ColumnSet("xrm_ultraduplum", "xrm_interestdueasattoday")
                    );

                    bool isUltraDuplum = loanAgreement.GetAttributeValue<bool>("xrm_ultraduplum");
                    UpdateLoanAgreementFromStatements(service, tracing, loanAgreement.Id, isUltraDuplum, loanAgreement);
                }

                // ---------------------------
                // CASE 2: Loan Statement create/update/delete
                // ---------------------------
                else if (context.PrimaryEntityName == "xrm_loanstatement")
                {
                    tracing.Trace("Processing Loan Statement logic...");

                    EntityReference oldLoanAgreement = null;
                    EntityReference newLoanAgreement = null;

                    Entity preImage = context.PreEntityImages.Contains("PreImage") ? context.PreEntityImages["PreImage"] : null;

                    if (preImage != null)
                    {
                        tracing.Trace("PreImage fields: {0}", string.Join(",", preImage.Attributes.Keys));

                        if (preImage.Attributes.Contains("xrm_loanagreement"))
                        {
                            oldLoanAgreement = preImage.GetAttributeValue<EntityReference>("xrm_loanagreement");
                            tracing.Trace("Old Loan Agreement from PreImage: {0}", oldLoanAgreement.Id);
                        }
                    }
                    else
                    {
                        tracing.Trace("No PreImage available (likely a Create).");
                    }

                    // --- Get new Loan Agreement (Target) ---
                    if (target != null && target.Attributes.Contains("xrm_loanagreement"))
                    {
                        newLoanAgreement = target.GetAttributeValue<EntityReference>("xrm_loanagreement");
                        tracing.Trace("New Loan Agreement from Target: {0}", newLoanAgreement.Id);
                    }

                    // --- DELETE ---
                    if (context.MessageName.Equals("Delete", StringComparison.OrdinalIgnoreCase))
                    {
                        if (oldLoanAgreement != null)
                        {
                            tracing.Trace("Delete detected. Recalculating old Loan Agreement: {0}", oldLoanAgreement.Id);
                            Recalculate(service, tracing, oldLoanAgreement.Id);
                        }
                        return;
                    }

                    // --- LOOKUP CHANGE ---
                    if (oldLoanAgreement != null && newLoanAgreement != null && oldLoanAgreement.Id != newLoanAgreement.Id)
                    {
                        tracing.Trace("Loan Agreement lookup changed.");

                        // Recalculate old Loan Agreement using PreImage
                        tracing.Trace("Recalculating old Loan Agreement (PreImage): {0}", oldLoanAgreement.Id);
                        RecalculateForOldLoanAgreement(service, tracing, oldLoanAgreement.Id, preImage);

                        // Recalculate new Loan Agreement using current Target
                        tracing.Trace("Recalculating new Loan Agreement (Target): {0}", newLoanAgreement.Id);
                        Recalculate(service, tracing, newLoanAgreement.Id);
                        return;
                    }

                    // --- NORMAL CREATE/UPDATE ---
                    EntityReference effective = newLoanAgreement ?? oldLoanAgreement;

                    if (effective != null)
                    {
                        tracing.Trace("Recalculating effective Loan Agreement: {0}", effective.Id);
                        Recalculate(service, tracing, effective.Id);
                    }
                    else
                    {
                        tracing.Trace("No Loan Agreement found to process.");
                    }
                }
            }
            catch (Exception ex)
            {
                tracing.Trace("Exception: {0}", ex.ToString());
                throw new InvalidPluginExecutionException("Error in UpdateLoanAgreement plugin: " + ex.Message, ex);
            }

            tracing.Trace("Plugin execution finished.");
        }

        private void Recalculate(IOrganizationService service, ITracingService tracing, Guid loanAgreementId)
        {
            Entity parent = service.Retrieve(
                "xrm_loanagreement",
                loanAgreementId,
                new ColumnSet("xrm_ultraduplum", "xrm_interestdueasattoday")
            );

            bool isUltraDuplum = parent.GetAttributeValue<bool>("xrm_ultraduplum");
            UpdateLoanAgreementFromStatements(service, tracing, loanAgreementId, isUltraDuplum, parent);
        }

        private void RecalculateForOldLoanAgreement(
            IOrganizationService service,
            ITracingService tracing,
            Guid oldLoanAgreementId,
            Entity loanStatementPreImage)
        {
            if (loanStatementPreImage == null) return;

            // Fetch latest statement linked to old Loan Agreement using PreImage
            QueryExpression query = new QueryExpression("xrm_loanstatement")
            {
                ColumnSet = new ColumnSet("xrm_capitaldue", "xrm_date"),
                Criteria =
                {
                    Conditions = { new ConditionExpression("xrm_loanagreement", ConditionOperator.Equal, oldLoanAgreementId) }
                },
                Orders = { new OrderExpression("xrm_date", OrderType.Descending) },
                TopCount = 1
            };

            EntityCollection result = service.RetrieveMultiple(query);

            decimal capitalValue = 0m;
            if (result.Entities.Any())
            {
                Entity latest = result.Entities.First();
                capitalValue = latest.GetAttributeValue<Money>("xrm_capitaldue")?.Value ?? 0m;
                tracing.Trace("Old Loan Agreement latest statement date: {0}, CapitalDue: {1}", latest.GetAttributeValue<DateTime?>("xrm_date"), capitalValue);
            }

            // Retrieve old loan agreement data
            Entity oldLoan = service.Retrieve(
                "xrm_loanagreement",
                oldLoanAgreementId,
                new ColumnSet("xrm_ultraduplum", "xrm_interestdueasattoday")
            );

            bool isUltraDuplum = oldLoan.GetAttributeValue<bool>("xrm_ultraduplum");
            UpdateLoanAgreementFromStatements(service, tracing, oldLoanAgreementId, isUltraDuplum, oldLoan);
        }

        private void UpdateLoanAgreementFromStatements(
            IOrganizationService service,
            ITracingService tracing,
            Guid loanAgreementId,
            bool isUltraDuplum,
            Entity loanAgreementData)
        {
            if (isUltraDuplum)
            {
                tracing.Trace("Ultraduplum = TRUE. Fetching interest and latest capital...");

                decimal interestValue = loanAgreementData.GetAttributeValue<Money>("xrm_interestdueasattoday")?.Value ?? 0m;

                QueryExpression query = new QueryExpression("xrm_loanstatement")
                {
                    ColumnSet = new ColumnSet("xrm_capitaldue", "xrm_date"),
                    Criteria =
                    {
                        Conditions = { new ConditionExpression("xrm_loanagreement", ConditionOperator.Equal, loanAgreementId) }
                    },
                    Orders = { new OrderExpression("xrm_date", OrderType.Descending) },
                    TopCount = 1
                };

                EntityCollection result = service.RetrieveMultiple(query);
                decimal capitalValue = 0m;
                if (result.Entities.Any())
                {
                    Entity latest = result.Entities.First();
                    capitalValue = latest.GetAttributeValue<Money>("xrm_capitaldue")?.Value ?? 0m;
                    tracing.Trace("Latest statement date: {0}, CapitalDue: {1}", latest.GetAttributeValue<DateTime?>("xrm_date"), capitalValue);
                }

                decimal absInterest = Math.Abs(interestValue);
                decimal absCapital = Math.Abs(capitalValue);

                Money finalInterest, finalCapital;

                if (Math.Abs(interestValue) >= Math.Abs(capitalValue))
                {
                    tracing.Trace("Interest (absolute) >= Capital (absolute). Using capital for both fields, preserving sign.");
                    finalInterest = new Money(capitalValue); // Preserve original sign
                    finalCapital = new Money(capitalValue);
                }
                else
                {
                    tracing.Trace("Interest (absolute) < Capital (absolute). Using both separately, preserving sign.");
                    finalInterest = new Money(interestValue); // Preserve original sign
                    finalCapital = new Money(capitalValue);
                }

                Entity update = new Entity("xrm_loanagreement", loanAgreementId)
                {
                    ["xrm_interestaccruedasatultraduplum"] = finalInterest,
                    ["xrm_capitalasatultraduplum"] = finalCapital
                };

                service.Update(update);
                tracing.Trace("Updated Loan Agreement. Interest: {0}, Capital: {1}", finalInterest.Value, finalCapital.Value);
            }
            else
            {
                tracing.Trace("Ultraduplum = FALSE. Clearing ultraduplum fields.");
                Entity update = new Entity("xrm_loanagreement", loanAgreementId)
                {
                    ["xrm_interestaccruedasatultraduplum"] = null,
                    ["xrm_capitalasatultraduplum"] = null
                };
                service.Update(update);
            }
        }
    }
}
