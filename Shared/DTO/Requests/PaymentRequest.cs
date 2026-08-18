using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Shared.DTO.Requests
{
    public class PaymentRequest
    {
        public string SuccessUrl { get; set; }
        public string CancelUrl { get; set; }
    }
}
