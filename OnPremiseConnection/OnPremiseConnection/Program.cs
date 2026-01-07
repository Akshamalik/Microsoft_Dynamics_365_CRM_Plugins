using System;
using Microsoft.Xrm.Tooling.Connector;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;



namespace OnPremiseConnection
{
    internal class Program
    {
        static void Main(string[] args)
        {

            string userid = "Administrator"; 
            string password = "Admin#^%";
            string domain = "cassini";      
            string orgname = "SevenLiving";
            string server = "sevenliving.cassinicloud.com.au";
            string port = "443";

            CrmServiceClient conn = new CrmServiceClient(new System.Net.NetworkCredential(userid, password, domain), server, port, orgname);

            IOrganizationService _orgService;
            _orgService = (IOrganizationService)conn.OrganizationServiceProxy;

            QueryExpression query = new QueryExpression("account");
            query.ColumnSet.AddColumns("email");

            EntityCollection result1 = _orgService.RetrieveMultiple(query);
            foreach (var a in result1.Entities)
            {
                Console.WriteLine("Name: " + a.Attributes["email"]);
            }
            Console.Read();
        }
    }
}
