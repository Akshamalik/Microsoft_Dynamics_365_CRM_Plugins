using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace PluginTester.Plugins
{
    public class CodeGenerate : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            IPluginExecutionContext context;
            IOrganizationServiceFactory serviceFactory;
            IOrganizationService service;
            ITracingService tracing;
            Entity target;
            string mpn = null, dpn = null, existingCode = null;

            try
            {
                context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
                serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
                service = serviceFactory.CreateOrganizationService(context.UserId);
                tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));

                // Get target entity
                if (!context.InputParameters.TryGetValue("Target", out object targetObj) || !(targetObj is Entity))
                    return;

                target = (Entity)targetObj;

                // Ensure the entity is fixer_rfq
                if (!target.LogicalName.Equals("fixer_rfq"))
                    return;

                // Check if stock code is already present
                if (target.Contains("fixer_acuutechstockcode"))
                    return;

                mpn = target.GetAttributeValue<string>("fixer_manufacturerpartnumber");
                dpn = target.GetAttributeValue<string>("fixer_distributorpartnumber");

                if (!IsValid(mpn) && !IsValid(dpn))
                    return;

                // Try to get existing stock code from MPN
                if (IsValid(mpn))
                {
                    existingCode = GetStockCodeByField(service, "fixer_manufacturerpartnumber", mpn, tracing);
                }

                // If not found, try to get from DPN
                if (!IsValid(existingCode) && IsValid(dpn))
                {
                    existingCode = GetStockCodeByField(service, "fixer_distributorpartnumber", dpn, tracing);
                }

                // If still not found, generate new one
                if (!IsValid(existingCode))
                {
                    existingCode = GenerateNewStockCode();
                }

                target["fixer_acuutechstockcode"] = existingCode;
                tracing.Trace($"Stock code set to: {existingCode}");
            }
            catch (Exception ex)
            {
                throw new InvalidPluginExecutionException("Error in CodeGenerate plugin: " + ex.Message);
            }
        }

        private string GetStockCodeByField(IOrganizationService service, string fieldName, string value, ITracingService tracing)
        {
            try
            {
                tracing.Trace($"Looking for existing stock code by {fieldName} = {value}");

                var query = new QueryExpression("fixer_rfq")
                {
                    ColumnSet = new ColumnSet("fixer_acuutechstockcode"),
                    Criteria = new FilterExpression
                    {
                        Conditions =
                        {
                            new ConditionExpression(fieldName, ConditionOperator.Equal, value)
                        }
                    },
                    TopCount = 1
                };

                var result = service.RetrieveMultiple(query);
                if (result.Entities.Count > 0)
                {
                    var code = result.Entities[0].GetAttributeValue<string>("fixer_acuutechstockcode");
                    tracing.Trace($"Found existing stock code: {code}");
                    return code;
                }

                return null;
            }
            catch (Exception ex)
            {
                throw new Exception($"Error retrieving stock code by field {fieldName}: {ex.Message}", ex);
            }
        }

        private string GenerateNewStockCode()
        {
            var random = new Random();
            var number = random.Next(100000, 999999);
            return $"ASC-{number}";
        }

        private bool IsValid(object attribute)
        {
            try
            {
                return attribute != null &&
                       attribute.ToString().ToLower() != "null" &&
                       attribute.ToString().ToLower() != "undefined" &&
                       !string.IsNullOrWhiteSpace(attribute.ToString());
            }
            catch
            {
                return false;
            }
        }
    }
}
