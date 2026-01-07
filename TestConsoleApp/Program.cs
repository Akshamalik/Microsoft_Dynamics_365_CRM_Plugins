using System;
using Microsoft.Xrm.Sdk;

namespace GetFormXml
{
    internal class Program
    {
        static void Main(string[] args)
        {
            try
            {
                // 🔹 Connection string for SOURCE environment
                var sourceConnectionString = @"AuthType=Office365;
                                               Url=https://orgfcuk.crm8.dynamics.com/;
                                                Username=aksham@xrmlabs.com;
                                                Password=W/847455250971av";

                CrmServiceClient sourceConn = new CrmServiceClient(sourceConnectionString);

                IOrganizationService sourceService;
                if (sourceConn.OrganizationWebProxyClient != null)
                    sourceService = (IOrganizationService)sourceConn.OrganizationWebProxyClient;
                else
                    sourceService = (IOrganizationService)sourceConn.OrganizationServiceProxy;

                if (sourceService == null)
                {
                    Console.WriteLine("❌ Connection to SOURCE Dataverse failed. Check credentials/URL.");
                    return;
                }

                Console.WriteLine("✅ Connected to SOURCE CRM successfully!");


                // 🔹 Connection string for DESTINATION environment
                var destinationConnectionString = @"AuthType=Office365;
                                                    Url=https://testingaksha.crm8.dynamics.com/;
                                                     Username=aksham@xrmlabs.com;
                                                     Password=W/847455250971av";

                CrmServiceClient destinationConn = new CrmServiceClient(destinationConnectionString);

                IOrganizationService destinationService;
                if (destinationConn.OrganizationWebProxyClient != null)
                    destinationService = (IOrganizationService)destinationConn.OrganizationWebProxyClient;
                else
                    destinationService = (IOrganizationService)destinationConn.OrganizationServiceProxy;

                if (destinationService == null)
                {
                    Console.WriteLine("❌ Connection to DESTINATION Dataverse failed. Check credentials/URL.");
                    return;
                }

                Console.WriteLine("✅ Connected to DESTINATION CRM successfully!");

                // 🔹 At this point, you have two services:
                //    sourceService → points to SOURCE environment
                //    destinationService → points to DESTINATION environment

                // Example: just a test query
                Console.WriteLine("Both environments connected successfully! You can now transfer data.");

            }
            catch (Exception ex)
            {
                Console.WriteLine("❌ Error: " + ex.Message);
            }

            Console.WriteLine("\nPress any key to exit...");
            Console.ReadKey();
        }
    }
}
