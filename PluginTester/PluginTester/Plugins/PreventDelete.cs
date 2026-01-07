using Microsoft.Xrm.Sdk.Query;
using Microsoft.Xrm.Sdk;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PluginTester.Plugins
{
    public class PreventDelete:IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            // Get context
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            // Ensure the plugin is triggered on Delete operation
            if (context.MessageName.ToLower() != "delete" || !context.InputParameters.Contains("Target"))
                return;

            // Get student ID from the delete request
            EntityReference studentRef = (EntityReference)context.InputParameters["Target"];
            Guid studentId = studentRef.Id;

            // Query the N:N Relationship Intersect Entity
            QueryExpression query = new QueryExpression("fixer_student_fixer_course");
            query.ColumnSet = new ColumnSet("fixer_studentid"); // Fetch only student field
            query.Criteria.AddCondition("fixer_studentid", ConditionOperator.Equal, studentId); // Check if student exists in the relationship

            // Execute query
            EntityCollection relatedRecords = service.RetrieveMultiple(query);

            // If the student is associated with any course, prevent deletion
            if (relatedRecords.Entities.Count > 0)
            {
                throw new InvalidPluginExecutionException("Cannot delete this student because they are enrolled in one or more courses.");
            }
        }
    }
}
