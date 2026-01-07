using System;
using System.Linq;
using System.ServiceModel;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace ProjectExpenseTracker
{
    public class CalculateHours : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            // Validate service provider
            if (!IsValid(serviceProvider)) return;

            // Obtain execution context
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            if (!IsValidContext(context)) return;

            try
            {
                // Retrieve and validate expense record
                Entity expenseRecord = (Entity)context.InputParameters["Target"];
                if (!IsValidExpenseRecord(expenseRecord)) return;

                // Retrieve organization service
                IOrganizationService service = GetOrganizationService(serviceProvider, context.UserId);

                // Calculate total project cost
                int totalCost = CalculateTotalProjectCost(service, expenseRecord);

                // Update project with total cost
                UpdateProjectTotalCost(service, expenseRecord, totalCost);
            }
            catch (FaultException<OrganizationServiceFault> ex)
            {
                throw new InvalidPluginExecutionException("An error occurred in the CalculateHours plugin.", ex);
            }
        }

        private bool IsValidContext(IPluginExecutionContext context)
        {
            return context != null &&
                   context.InputParameters.Contains("Target") &&
                   context.InputParameters["Target"] is Entity entity &&
                   entity.LogicalName == "fixer_projectexpense";
        }

        private bool IsValidExpenseRecord(Entity expenseRecord)
        {
            return expenseRecord != null && expenseRecord.Contains("fixer_relatedproject");
        }

        private IOrganizationService GetOrganizationService(IServiceProvider serviceProvider, Guid userId)
        {
            IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            return serviceFactory.CreateOrganizationService(userId);
        }

        private int CalculateTotalProjectCost(IOrganizationService service, Entity expenseRecord)
        {
            Guid projectId = expenseRecord.GetAttributeValue<EntityReference>("fixer_relatedproject").Id;

            QueryExpression query = new QueryExpression("fixer_projectexpense")
            {
                ColumnSet = new ColumnSet("fixer_expenseamount"),
                Criteria = new FilterExpression()
                {
                    Conditions =
                    {
                        new ConditionExpression("fixer_relatedproject", ConditionOperator.Equal, projectId)
                    }
                }
            };

            EntityCollection projectExpenses = service.RetrieveMultiple(query);
            return projectExpenses.Entities
                .Where(expense => expense.Contains("fixer_expenseamount"))
                .Sum(expense => expense.GetAttributeValue<int>("fixer_expenseamount"));
        }

        private void UpdateProjectTotalCost(IOrganizationService service, Entity expenseRecord, int totalCost)
        {
            Guid projectId = expenseRecord.GetAttributeValue<EntityReference>("fixer_relatedproject").Id;
            Entity updatedProject = new Entity("fixer_projects", projectId)
            {
                ["fixer_totalhours"] = totalCost
            };
            service.Update(updatedProject);
        }

        private bool IsValid(object attribute)
        {
            if (attribute == null) return false;
            if (attribute is string str) return !string.IsNullOrWhiteSpace(str) && str != "null" && str != "undefined";
            if (attribute is Guid guid) return guid != Guid.Empty;
            if (attribute is int || attribute is long || attribute is double || attribute is bool) return true;
            return true;
        }
    }
}
