using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Crm.Sdk.Messages;
using System.Globalization;
namespace PluginTester.PluginBase
{
    public abstract class PluginBase : IPlugin
    {
        protected class LocalPluginExecution
        {
            internal IServiceProvider serviceProvider { get; set; }
            internal IPluginExecutionContext pluginContext { get; set; }
            internal IOrganizationService orgService { get; set; }
            internal ITracingService tracingService { get; set; }
            internal IOrganizationServiceFactory serviceFactory { get; set; }

            public LocalPluginExecution(IServiceProvider serviceProvider)
            {
                if (serviceProvider == null)
                {
                    throw new ArgumentNullException("serviceProvider");
                }
                this.pluginContext=(IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
                this.serviceFactory=(IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
                this.orgService = this.serviceFactory.CreateOrganizationService(this.pluginContext.UserId);
                this.tracingService=(ITracingService)serviceProvider.GetService(typeof(ITracingService));
            }
            public void TraceMessage(string message) {

                if (string.IsNullOrWhiteSpace(message))
                {
                    return;
                }

                if (this.pluginContext != null) {
                    this.tracingService.Trace("Invalid Plugin execution context");
                }

                else
                {
                    this.tracingService.Trace(message);
                }
                    
            }
        }
        public void Execute(IServiceProvider serviceProvider)
        {
            if(serviceProvider == null) { throw new InvalidPluginExecutionException("serviceProvider"); }
            LocalPluginExecution localPluginExecution = new LocalPluginExecution(serviceProvider);
            try
            {
                ExecutePluginLogic(localPluginExecution);
            }
            catch (Exception ex)
            {
                throw new InvalidPluginExecutionException("An error occurred in the plugin", ex);
            }
        }
        protected virtual void ExecutePluginLogic(LocalPluginExecution localPluginExecution)
        {
            
        }
    }
}
