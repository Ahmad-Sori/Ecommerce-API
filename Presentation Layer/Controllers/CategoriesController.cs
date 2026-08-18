using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Enums;
using Business_Layer.Business;
using Microsoft.AspNetCore.RateLimiting;
using Presentation_Layer.Policies;
using Presentation_Layer.Extensions;
using Shared.DTO.Models;

namespace Presentation_Layer.Controllers;

[ApiController]
[Route("api/categories")]
public class CategoriesController : ControllerBase
{
    private readonly ILogger<CategoriesController> _logger;

    public CategoriesController(ILogger<CategoriesController> logger)
    {
        this._logger = logger;
    }


    [EnableRateLimiting(RateLimitPolicies.LargePublicRead)]
    [AllowAnonymous]
    [HttpGet("all")]
    public async Task<IActionResult> Get()
    {
        List<CategoryDTO> categories = await Category.GetAll();

        if (categories == null)
        {
            return Ok(new List<CategoryDTO>());
        }

        return Ok(categories);
    }



    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    [AllowAnonymous]
    [HttpGet("{id}")]
    public async Task<IActionResult> Get(int id)
    {
        Category category = await Category.GetById(id);

        if (category == null)
        {
            return NotFound();
        }

        return Ok(category.DTO);
    }



    [EnableRateLimiting(RateLimitPolicies.Write)]
    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Add(CategoryDTO dto)
    {
        Category category = new Category()
        {
            Name = dto.Name
        };


        if (!await category.Save())
        {
            return Problem("Something went wrong", statusCode: StatusCodes.Status500InternalServerError);
        }

        _logger.LogInformation("Admin with Id = {0} Add Category = {1}", User.GetUserIdAsString(), category);

        return Ok(new
        {
            CategoryId = category.Id
        });
    }



    [EnableRateLimiting(RateLimitPolicies.Write)]
    [Authorize(Roles = "Admin")]
    [HttpPut]
    public async Task<IActionResult> Update(CategoryDTO dto)
    {
        Category category = await Category.GetById(dto.Id);

        if (category == null)
        {
            return NotFound();
        }

        var oldInfo = new
        {
            Name = category.Name
        };

        category.Name = dto.Name;

        if (!await category.Save())
        {
            return Problem("Something went wrong", statusCode: StatusCodes.Status500InternalServerError);
        }

        var newInfo = new
        {
            Name = category.Name
        };

        _logger.LogInformation("Admin with Id = {0} Change Category With CategoryId = {1} From {2} To {3}", User.GetUserIdAsString(), category.Id, oldInfo, newInfo);

        return NoContent();
    }


}