using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Shared.DTO.Requests
{
    public class RefreshTokensRequest
    {
        public string Email { get; set; }
        public string RefreshToken { get; set; }

    }
}
