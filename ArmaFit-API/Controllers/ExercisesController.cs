using ArmaFit_API.Data;
using ArmaFit_API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ArmaFit_API.Controllers;

[ApiController]
[Route("api/exercises")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public class ExercisesController(AppDbContext db) : ControllerBase
{
    /// <summary>List the exercise catalog (used to pick an exerciseId for a workout).</summary>
    [HttpGet]
    [ProducesResponseType<List<ExerciseDto>>(StatusCodes.Status200OK)]
    public async Task<List<ExerciseDto>> GetAll(int page = 1, int pageSize = 20)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        return await db.Exercises.OrderBy(e => e.Name).Skip((page - 1) * pageSize).Take(pageSize).Select(e => new ExerciseDto(e.Id, e.Name, e.Description)).ToListAsync();
    }

    /// <summary>Get one exercise.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType<ExerciseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExerciseDto>> Get(int id)
    {
        var exercise = await db.Exercises.FindAsync(id);
        if (exercise == null) return ExerciseNotFound(id);

        return ExerciseDto.From(exercise);
    }

    /// <summary>Add an exercise to the catalog. Admins only.</summary>
    [HttpPost]
    [Authorize(Roles = nameof(UserRole.Admin))]
    [ProducesResponseType<ExerciseDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ExerciseDto>> Create(ExerciseRequest req)
    {
        var exercise = new Exercise { Name = req.Name, Description = req.Description };
        db.Exercises.Add(exercise);
        await db.SaveChangesAsync();

        return CreatedAtAction(nameof(Get), new { id = exercise.Id }, ExerciseDto.From(exercise));
    }

    /// <summary>Rename or redescribe an exercise. Admins only.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Roles = nameof(UserRole.Admin))]
    [ProducesResponseType<ExerciseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExerciseDto>> Update(int id, ExerciseRequest req)
    {
        var exercise = await db.Exercises.FindAsync(id);
        if (exercise == null) return ExerciseNotFound(id);

        exercise.Name = req.Name;
        exercise.Description = req.Description;
        await db.SaveChangesAsync();

        return ExerciseDto.From(exercise);
    }

    /// <summary>Delete an exercise that no workout or workout log uses. Admins only.</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Roles = nameof(UserRole.Admin))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int id)
    {
        var exercise = await db.Exercises.FindAsync(id);
        if (exercise == null) return ExerciseNotFound(id);

        // The foreign keys cascade, so deleting a used exercise would silently delete athletes' workouts and logged sets.
        // ponytail: check-then-delete race; switch those FKs to ON DELETE RESTRICT if concurrent edits ever matter.
        if (await db.WorkoutExercises.AnyAsync(w => w.ExerciseId == id) || await db.WorkoutLogSets.AnyAsync(s => s.ExerciseId == id))
            return Problem($"Exercise {id} is used in workouts or workout logs.", statusCode: StatusCodes.Status409Conflict);

        db.Exercises.Remove(exercise);
        await db.SaveChangesAsync();

        return NoContent();
    }

    private ObjectResult ExerciseNotFound(int id) =>
        Problem($"Exercise {id} not found.", statusCode: StatusCodes.Status404NotFound);
}
