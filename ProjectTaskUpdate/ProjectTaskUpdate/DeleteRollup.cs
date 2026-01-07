using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using System;
using System.Diagnostics.Eventing.Reader;
using System.Runtime.Remoting.Contexts;
namespace UpdateTaskHours
{
    public class UpdateHours : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            IPluginExecutionContext context;
            IOrganizationServiceFactory serviceFactory;
            IOrganizationService service;
            Entity task;
            Entity taskImage;

            try
            {
                // Initialize context and service objects
                context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
                serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
                service = serviceFactory.CreateOrganizationService(context.UserId);

                if (!context.InputParameters.Contains("Target") || !(context.InputParameters["Target"] is Entity))
                    return;

                task = (Entity)context.InputParameters["Target"];

                //check the operation
                if (context.MessageName.ToLower() == "create")
                {
                    // For create
                    if (task.Contains("fixer_project"))
                    {
                        var projectRef = task.GetAttributeValue<EntityReference>("fixer_project");
                        if (projectRef != null && projectRef.Id != Guid.Empty)
                        {
                            // Trigger rollup calculation
                            CalculateRollupFieldRequest request = new CalculateRollupFieldRequest
                            {
                                Target = new EntityReference("fixer_projects", projectRef.Id),
                                FieldName = "fixer_totaltaskhours"
                            };
                            service.Execute(request);
                        }

                    }
                    else if (context.MessageName.ToLower() == "update")
                    {
                        // For update
                        if (context.PreEntityImages.Contains("preimage"))
                        {
                            taskImage = (Entity)context.PreEntityImages["preimage"];
                            var projectRef = task.GetAttributeValue<EntityReference>("fixer_project");
                            if (projectRef != null && projectRef.Id != Guid.Empty)
                            {
                                // Trigger rollup calculation
                                CalculateRollupFieldRequest request = new CalculateRollupFieldRequest
                                {
                                    Target = new EntityReference("fixer_projects", projectRef.Id),
                                    FieldName = "fixer_totaltaskhours"
                                };
                                service.Execute(request);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                throw new InvalidPluginExecutionException("An error occurred in the UpdateTaskHours plugin: " + ex.Message, ex);
            }

        }
    }
    public class PreDeleteRollup : IPlugin
    {
        IPluginExecutionContext context;
        IOrganizationServiceFactory serviceFactory;
        IOrganizationService service;
        Entity targetEntity = null;
        Guid parentID = Guid.Empty;


        public void Execute(IServiceProvider serviceProvider)
        {
            context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            service = serviceFactory.CreateOrganizationService(context.UserId);
            ITracingService tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            try
            {
                if (context.MessageName.ToLower() == "delete")
                {
                    targetEntity = context.PreEntityImages.Contains("preimage") ? context.PreEntityImages["preimage"] : null;
                }
                if (targetEntity == null)
                {
                    tracing.Trace("Invalid Target");
                    return;
                }
                parentID = targetEntity.Contains("fixer_project") && targetEntity.GetAttributeValue<EntityReference>("fixer_project") != null ?
                    targetEntity.GetAttributeValue<EntityReference>("fixer_project").Id : Guid.Empty;
                if (parentID != Guid.Empty)
                {
                    context.SharedVariables.Add("ParentID", parentID.ToString());
                }
                else
                {
                    tracing.Trace("Invalid parent");
                    return;
                }
            }
            catch (Exception ex)
            {
                tracing.Trace("Error:{0}", ex.Message);
                throw new InvalidPluginExecutionException("An error occured in the plugin execution", ex);
            }
        }
    }
    public class DeleteRollup : IPlugin
    {
        IPluginExecutionContext context;
        IOrganizationServiceFactory serviceFactory;
        IOrganizationService service;

        Guid parentID = Guid.Empty;


        public void Execute(IServiceProvider serviceProvider)
        {
            context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            service = serviceFactory.CreateOrganizationService(context.UserId);
            ITracingService tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            try
            {
                if (context.MessageName.ToLower() != "delete")
                {
                    tracing.Trace("Invalid message");
                    return;
                }
                if (context.SharedVariables.Contains("ParentID"))
                {
                    parentID = new Guid((string)context.SharedVariables["ParentID"]);
                    tracing.Trace("ParentID from SharedVariables: {0}", parentID.ToString());

                    CalculateRollupFieldRequest request = new CalculateRollupFieldRequest
                    {
                        Target = new EntityReference("fixer_projects", parentID),
                        FieldName = "fixer_totaltaskhours"

                    };
                    service.Execute(request);
                    tracing.Trace("Rollup calculation triggered successfully for ParentID: {0}", parentID.ToString());

                    CalculateRollupFieldResponse reponse = (CalculateRollupFieldResponse)service.Execute(request);

                }
                else
                {
                    tracing.Trace("Invalid parent");
                    return;
                }
            }
            catch (Exception ex)
            {
                tracing.Trace("Error:{0}", ex.Message);
                throw new InvalidPluginExecutionException("An error occured in the plugin execution", ex);
            }
        }
    }

}