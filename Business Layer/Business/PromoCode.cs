using Enums;
using Models;
using Data_Layer.Data;
using System.Runtime.CompilerServices;
using System.Numerics;
using Business_Layer.Interfaces;
using Models.DTO.Models;

namespace Business_Layer.Business;

public class PromoCode : IOwnable
{
    protected EnRecordMode Mode;

    public int Id { get; protected set; }
    public string Code { get; init; }
    public int ProductId { get; init; }
    public decimal Discount { get; init; }
    public bool IsEnable { get; set; }
    public int UserId { get; init; }
    public EnDiscountType Type { get; init; }

    private int _quantity;
    public int Quantity
    {
        get
        {
            return _quantity;
        }
        set
        {
            _quantity = _quantity > value ? _quantity : value;
        }
    }

    private DateTime _expiryDate;
    public DateTime ExpiryDate
    {
        get
        {
            return _expiryDate;
        }
        set
        {
            _expiryDate = _expiryDate > value ? _expiryDate : value;
        }
    }

    public PromoCodeDTO DTO => new PromoCodeDTO
    {
        Id = this.Id,
        Code = this.Code,
        ProductId = this.ProductId,
        Discount = this.Discount,
        Quantity = this.Quantity,
        ExpiryDate = this.ExpiryDate,
        IsEnable = this.IsEnable,
        UserId = this.UserId,
        TypeId = (byte)Type
    };

    public PromoCode()
    {
        this.Id = 0;
        this.Code = null!;
        this.ProductId = 0;
        this.UserId = 0;
        this.Type = EnDiscountType.Percent;
        this.Discount = 0;
        this.Quantity = 0;
        this.ExpiryDate = DateTime.UtcNow;
        this.IsEnable = false;

        Mode = EnRecordMode.Add;
    }

    private PromoCode(PromoCodeDTO dto)
    {
        this.Id = dto.Id;
        this.Code = dto.Code;
        this.ProductId = dto.ProductId;
        this.Discount = dto.Discount;
        this.Quantity = dto.Quantity;
        this.ExpiryDate = dto.ExpiryDate;
        this.IsEnable = dto.IsEnable;
        this.UserId = dto.UserId;
        this.Type = (EnDiscountType)dto.TypeId;

        Mode = EnRecordMode.Update;
    }

    public static async Task<PromoCode> GetById(int promocodeId)
    {
        PromoCodeDTO dto = await PromoCodeData.GetById(promocodeId);

        if (dto == null)
        {
            return null!;
        }
        else
        {
            return new PromoCode(dto);
        }
    }

    public static async Task<PromoCode> GetByCodeAndProductId(string code, int productId)
    {
        PromoCodeDTO dto = await PromoCodeData.GetByCodeAndProductId(code, productId);

        if (dto == null)
        {
            return null!;
        }
        else
        {
            return new PromoCode(dto);
        }
    }

    public static async Task<List<PromoCodeDTO>> GetByUserId(int userId)
    {
        return await PromoCodeData.GetByUserId(userId);
    }

    public async Task<bool> Save()
    {
        switch (Mode)
        {
            case EnRecordMode.Add:
                {
                    int? id = await PromoCodeData.Add(this.DTO);

                    if (id != null)
                    {
                        this.Id = id.Value;
                        Mode = EnRecordMode.Update;
                        return true;
                    }
                    else
                    {
                        return false;
                    }
                }

            case EnRecordMode.Update:
                {
                    return await PromoCodeData.Update(this.DTO);
                }
        }

        return false;
    }

    public bool IsExpired()
    {
        return this.ExpiryDate > DateTime.UtcNow;
    }

    public void Toggle()
    {
        IsEnable = !IsEnable;
    }

}
