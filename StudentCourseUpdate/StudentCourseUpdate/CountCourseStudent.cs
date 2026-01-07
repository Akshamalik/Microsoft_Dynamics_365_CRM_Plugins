using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace StudentCourseUpdate
{
    public class CountCourseStudent : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            EntityReference studentRef, courseRef;
            string relationshipName;
            try
            {
                // Validate Service Provider
                if (!IsValid(serviceProvider)) return;

                // Get Execution Context
                IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

                // Validate Context
                if (!IsValid(context)) return;

                // Validate Message
                if (context.MessageName.ToLower() != "associate" && context.MessageName.ToLower() != "disassociate")
                    return;

                // Get Relationship Name
                if (!context.InputParameters.Contains("Relationship") || !(context.InputParameters["Relationship"] is Relationship relationship))
                    return;

                // Verify Relationship Name
                relationshipName = relationship.SchemaName;
                if (relationshipName != "fixer_Student_fixer_Course_fixer_Course") return;

                // Validate Input Parameters
                if (!context.InputParameters.Contains("Target") || !(context.InputParameters["Target"] is EntityReference targetEntity) ||
                    !context.InputParameters.Contains("RelatedEntities") || !(context.InputParameters["RelatedEntities"] is EntityReferenceCollection relatedEntities) ||
                    relatedEntities.Count == 0)
                    return;

                // Get Primary and Related Entities
                studentRef = targetEntity.LogicalName == "fixer_student" ? targetEntity : relatedEntities[0];
                courseRef = targetEntity.LogicalName == "fixer_course" ? targetEntity : relatedEntities[0];

                // Validate Entities
                if (!IsValid(studentRef) || !IsValid(courseRef) || studentRef.LogicalName != "fixer_student" || courseRef.LogicalName != "fixer_course")
                    return;


                // Get Organization Service
                IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
                IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

                // Update Student & Course Count
                UpdateCourseStudentCount(service, studentRef, courseRef, context.MessageName.ToLower());
            }
            catch (Exception ex)
            {
                throw new InvalidPluginExecutionException("Error: " + ex.Message, ex);
            }
        }

        /// <summary>
        /// Updates the course and student count based on the operation type.
        /// </summary>
        private void UpdateCourseStudentCount(IOrganizationService service, EntityReference studentRef, EntityReference courseRef, string operation)
        {
            string functionName = "UpdateCourseStudentCount";
            Entity student, course;
            int studentCourseCount, courseStudentCount;
            try
            {
                // Retrieve Student & Course Entities
                student = service.Retrieve("fixer_student", studentRef.Id, new ColumnSet("fixer_coursecount"));
                course = service.Retrieve("fixer_course", courseRef.Id, new ColumnSet("fixer_studentcount"));

                
                // Get Existing Counts
                studentCourseCount = student.Contains("fixer_coursecount") ? student.GetAttributeValue<int>("fixer_coursecount") : 0;
                courseStudentCount = course.Contains("fixer_studentcount") ? course.GetAttributeValue<int>("fixer_studentcount") : 0;

                // Update Count Based on Operation
                if (operation == "associate")
                {
                    student["fixer_coursecount"] = studentCourseCount + 1;
                    course["fixer_studentcount"] = courseStudentCount + 1;
                }
                else if (operation == "disassociate")
                {
                    student["fixer_coursecount"] = Math.Max(0, studentCourseCount - 1);
                    course["fixer_studentcount"] = Math.Max(0, courseStudentCount - 1);
                }

                // Perform Update
                service.Update(student);
                service.Update(course);
            }
            catch (Exception ex)
            {
                throw new InvalidPluginExecutionException($"{functionName} encountered an error: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Checks if an object is valid.
        /// </summary>
        private bool IsValid(object attribute)
        {
            string functionName = "IsValid";
            bool isValid = false;

            try
            {
                // Validate the attribute and return true or false accordingly
                if (attribute != null && attribute.ToString().ToLower() != "null" &&
                    attribute.ToString().ToLower() != "undefined" && !string.IsNullOrWhiteSpace(attribute.ToString()))
                {
                    isValid = true;
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"{functionName} encountered an error: {ex.Message}", ex);
            }

            return isValid;
        }
    }
}
