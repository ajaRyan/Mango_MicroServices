using System.ComponentModel.DataAnnotations;

namespace Mango.Web.Utility
{
    public class MaxExtentionAtribute : ValidationAttribute
    {
        private readonly int _MaxSize;
        public MaxExtentionAtribute(int maxSize)
        {
            _MaxSize = maxSize;
        }
        protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
        {
            var file = value as IFormFile;
            if (file != null)
            {
                if (file.Length > _MaxSize * 1024 * 1024)
                {
                    return new ValidationResult($"Max photo size is {_MaxSize}MB.");
                }
            }
            return ValidationResult.Success;
        }
    }
}
