using System;
using System.Activities;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Workflow;
using Microsoft.Xrm.Sdk.Query;
using System.Linq.Expressions;
using System.Security.Policy;

namespace CoreActivities
{
    public class TotalMarkupUpdate : CodeActivity
    {
        [Input("RFQ")]
        [ReferenceTarget("fixer_rfq")]
        public InArgument<EntityReference> RfqReference { get; set; }

        [Output("Total Markup Amount")]
        public OutArgument<decimal> TotalMarkupAmount { get; set; }

        protected override void Execute(CodeActivityContext context)
        {
            // Setup service
            IWorkflowContext workflowContext = context.GetExtension<IWorkflowContext>();
            IOrganizationServiceFactory serviceFactory = context.GetExtension<IOrganizationServiceFactory>();
            IOrganizationService service = serviceFactory.CreateOrganizationService(workflowContext.UserId);

            var rfqRef = RfqReference.Get(context);
            if (rfqRef == null)
                return;

            decimal totalMarkup = 0;

            // Query all related Markups (child records)
            var query = new QueryExpression("fixer_supplierandmarkup")
            {
                ColumnSet = new ColumnSet("fixer_quantity", "fixer_costperunit", "fixer_markup"),
                Criteria =
                {
                    Conditions =
                    {
                        new ConditionExpression("fixer_rfq", ConditionOperator.Equal, rfqRef.Id)
                    }
                }
            };

            var markups = service.RetrieveMultiple(query);

            foreach (var markup in markups.Entities)
            {
                int quantity = markup.GetAttributeValue<int>("fixer_quantity");
                decimal costPerUnit = markup.GetAttributeValue<Money>("fixer_costperunit")?.Value ?? 0;
                decimal markupPercentage = markup.GetAttributeValue<decimal>("fixer_markup");

                decimal markupAmount = quantity * costPerUnit * (markupPercentage / 100);
                totalMarkup += markupAmount;
            }

            // Update RFQ with new total
            Entity rfqToUpdate = new Entity("fixer_rfq", rfqRef.Id);
            rfqToUpdate["fixer_totalmarkupamount"] = new Money(totalMarkup);
            service.Update(rfqToUpdate);

            // Set output
            TotalMarkupAmount.Set(context, totalMarkup);
        }
    }
}
