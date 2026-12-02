import React, { useEffect, useState } from 'react';
import { Plus, Sparkles, TriangleAlert } from 'lucide-react';
import HomeDialog from '../shared/Dialog';
import { FoodArt, Stepper } from '../shared/ClientUI';
import { money } from '../shared/demoModel';
import { remainingStock } from './recommendation';

export default function SuggestionResultDialog({ db, productId, cart, onAdd, onClose }) {
  const product = db.products.find(p => p.id === productId && p.is_active);
  const [quantity, setQuantity] = useState(1);
  const stock = product ? remainingStock(db, product) : 0;
  const alreadyInCart = cart[productId] || 0;
  // The customer may order up to the server limit of 99 portions, minus what the cart already holds.
  const limit = Math.max(0, Math.min(99 - alreadyInCart, stock - alreadyInCart));
  const amount = Math.min(quantity, limit);
  const category = db.product_categories.find(c => c.id === product?.category_id)?.name;
  useEffect(() => { setQuantity(1); }, [productId]);
  return <HomeDialog title="Món ngon dành cho bạn" eyebrow="NEXORA KITCHEN / HÔM NAY ĂN GÌ?" className="today-result-dialog" onClose={onClose}>
    <div className="today-prize-hero">
      <span className="today-prize-badge"><Sparkles size={12}/> GỢI Ý HÔM NAY</span>
      {product ? <FoodArt product={product} eager/> : <span className="today-prize-art"><TriangleAlert size={44} aria-hidden="true"/></span>}
      <h3>{product?.name || 'Món không còn trong thực đơn'}</h3>
      <p>{product ? `${category || 'Món ăn'} · ${money(product.current_price)} / phần` : 'Món này vừa hết hàng hoặc ngừng bán.'}</p>
    </div>
    <div className="today-prize-checkout">
      <div className="today-prize-quantity">
        <div><strong>Số lượng thêm</strong><small>{product ? `Còn ${stock} phần · Đã chọn ${alreadyInCart}` : 'Không còn món để thêm'}</small></div>
        {product && limit > 0 && <Stepper name={product.name} value={amount} max={limit} onChange={value => setQuantity(Math.max(1, value))}/>}
      </div>
      <div className="today-prize-total">
        <span>Tạm tính</span>
        <strong>{money((product?.current_price || 0) * amount)}</strong>
      </div>
      <button type="button" className="home-button primary" disabled={!product || amount <= 0}
        onClick={() => { onAdd(productId, amount); onClose(); }}><Plus size={16}/> Thêm vào giỏ</button>
      {!product && <p className="home-alert" role="alert">Món này không còn bán. Bạn có thể quay lại thực đơn để chọn món khác.</p>}
      {product && limit <= 0 && <p className="home-alert" role="alert">Bạn đã chọn hết số phần còn hàng của món này.</p>}
      <p className="today-add-instead">Thêm vào giỏ để chọn phương thức thanh toán và đặt món.</p>
    </div>
  </HomeDialog>;
}
