using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
namespace PluginTester.Plugins
{
    public class Student_SetFees : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            try
            {
                IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
                if (context.InputParameters.Contains("Target") && context.InputParameters["Target"] is EntityReference)
                {
                    IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
                    IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);
                    EntityReference studentEntityRef = null, courseEntityRef = null;
                    Entity CourseEntity = null;
                    Money CourseFee = null, universityFee = null, totalFee = null;

                    if (context.InputParameters.Contains("CourseName"))
                    {
                        courseEntityRef = context.InputParameters["CourseName"] as EntityReference;
                    }
                    if (context.InputParameters.Contains("UniversityFee"))
                    {
                        universityFee = context.InputParameters["UniversityFee"] as Money;
                    }
                    else
                    {
                        universityFee = new Money(0);
                    }
                    CourseEntity = service.Retrieve(courseEntityRef.LogicalName, courseEntityRef.Id, new ColumnSet("fixer_coursefee"));
                    if (CourseEntity != null && CourseEntity.Contains("fixer_coursefee"))
                    {
                        CourseFee = (Money)CourseEntity["fixer_coursefee"];
                    }
                    else
                    {
                        CourseFee = new Money(0);
                    }
                    totalFee = new Money(CourseFee.Value + universityFee.Value);

                    //Set the output parameters
                    context.OutputParameters["TotalFee"] = totalFee;
                    context.OutputParameters["CourseFee"] = CourseFee;
                }
            }
            catch (Exception e)
            {
                throw new InvalidPluginExecutionException(e.Message);
            }
        }
    }
}
