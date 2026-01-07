using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Xrm.Sdk;

namespace PluginTester.Plugins
{
    public class ExecutionOrderEx : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            if (context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity)
            {
                Entity contact = (Entity)context.InputParameters["Target"];

                if (contact.Contains("telephone1"))
                {
                    string phoneNumber = contact["telephone1"].ToString();

                    // Check if phone number contains exactly 10 digits
                    if (!System.Text.RegularExpressions.Regex.IsMatch(phoneNumber, @"^\d{10}$"))
                    {
                        throw new InvalidPluginExecutionException("Phone number must contain exactly 10 digits.");
                    }
                }
            }
        }
    }
    public class FormatPhoneNumber : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            if (context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity)
            {
                Entity contact = (Entity)context.InputParameters["Target"];

                if (contact.Contains("telephone1"))
                {
                    string phoneNumber = contact["telephone1"].ToString();

                    // Format phone number (1234567890 → (123) 456-7890)
                    string formattedNumber = $"({phoneNumber.Substring(0, 3)}) {phoneNumber.Substring(3, 3)}-{phoneNumber.Substring(6, 4)}";

                    contact["telephone1"] = formattedNumber;
                }
            }
        }
    }

}
